using System.Net.Mail;
using StudentHostelSystem.Models;
using StudentHostelSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

[Authorize]
public class VisitorController(
    DB db,
    BillingVisitorHelper nh,
    IConfiguration cf,
    HostelAutomationService automation) : Controller
{
    private const int PageSize = 8;

    private (TimeOnly Start, TimeOnly End, int MaxPerDay) GetVisitorRules()
    {
        var start = TimeOnly.TryParse(cf["HostelSettings:VisitingStartTime"], out var s) ? s : new TimeOnly(8, 0);
        var end = TimeOnly.TryParse(cf["HostelSettings:VisitingEndTime"], out var e) ? e : new TimeOnly(20, 0);
        int max = cf.GetValue("HostelSettings:MaxVisitorsPerDay", 5);
        return (start, end, max);
    }

    // Only students who currently live in the hostel can register visitors
    private bool LivesInHostel(int studentId) =>
        db.RoomApplications.Any(a => a.StudentId == studentId &&
            (a.Status == AppStatus.CheckedIn || a.Status == AppStatus.CheckOutRequested));

    private const string NoRoomMessage = "You can register visitors only after you have checked in to a hostel room.";

    private void PopulateRuleHints(VisitRequestFormVM vm)
    {
        var (start, end, max) = GetVisitorRules();
        vm.VisitingStart = start;
        vm.VisitingEnd = end;
        vm.MaxVisitorsPerDay = max;
    }

    private List<string> ValidateVisitRequest(VisitRequestFormVM vm, int studentId, int? excludeRequestId = null)
    {
        var (start, end, maxPerDay) = GetVisitorRules();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var nowTime = TimeOnly.FromDateTime(DateTime.Now);

        // 1. Must register BEFORE the visit
        if (vm.VisitDate < today)
        {
            ModelState.AddModelError("VisitDate", "Visit date must be today or in the future.");
        }
        else if (vm.VisitDate == today && vm.ArrivalTime <= nowTime)
        {
            ModelState.AddModelError("ArrivalTime", "Arrival time must be later than the current time.");
        }

        // 2. Visiting hours check
        if (vm.ArrivalTime < start || vm.ArrivalTime > end)
        {
            ModelState.AddModelError("ArrivalTime", $"Arrival time must be within visiting hours ({start:hh\\:mm tt} - {end:hh\\:mm tt}).");
        }

        // 3. Clean & validate multiple visitor names
        var cleanedNames = (vm.VisitorNames ?? [])
            .Select(n => n?.Trim() ?? "")
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();

        if (cleanedNames.Count == 0)
        {
            ModelState.AddModelError("VisitorNames", "Please enter at least one visitor name.");
        }
        else if (cleanedNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != cleanedNames.Count)
        {
            ModelState.AddModelError("VisitorNames", "Duplicate visitor names in the same request are not allowed.");
        }

        // 4. Max visitors per day check (active requests on that date for the student)
        if (cleanedNames.Count > 0)
        {
            int existingCount = db.VisitRequests
                .Where(v => v.StudentId == studentId
                            && v.VisitDate == vm.VisitDate
                            && v.Status != "Rejected"
                            && v.Status != "Cancelled"
                            && v.Status != "Expired"
                            && (!excludeRequestId.HasValue || v.Id != excludeRequestId.Value))
                .SelectMany(v => v.Visitors)
                .Count();

            if (existingCount + cleanedNames.Count > maxPerDay)
            {
                int remaining = Math.Max(0, maxPerDay - existingCount);
                ModelState.AddModelError("VisitorNames",
                    $"Daily visitor limit exceeded. Maximum {maxPerDay} visitor(s) allowed per day (remaining quota for {vm.VisitDate:dd MMM yyyy}: {remaining}).");
            }
        }

        return cleanedNames;
    }

    // =========================================================================
    // STUDENT: Visit History & Listing
    // =========================================================================
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Index(string? status, int page = 1)
    {
        if (page < 1) page = 1;
        await automation.ExpireNoShowVisitsAsync();

        int studentId = BillingVisitorHelper.GetUserId(User);
        var query = db.VisitRequests
            .Include(v => v.Visitors)
            .Where(v => v.StudentId == studentId);

        if (!string.IsNullOrEmpty(status) && status != "All")
            query = query.Where(v => v.Status == status);

        var list = query
            .OrderByDescending(v => v.VisitDate)
            .ThenByDescending(v => v.Id)
            .ToPagedList(page, PageSize);

        ViewBag.Status = status ?? "All";

        if (Request.IsAjax())
            return PartialView("_StudentVisitList", list);

        return View(list);
    }

    // =========================================================================
    // STUDENT: Create Visitor Registration (Multiple Visitors)
    // =========================================================================
    [Authorize(Roles = "Student")]
    public IActionResult Create()
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        if (!LivesInHostel(studentId))
        {
            TempData["Error"] = NoRoomMessage;
            return RedirectToAction("Index");
        }
        var student = db.Students.Find(studentId);
        var vm = new VisitRequestFormVM
        {
            ContactPhone = student?.Phone ?? "",
            VisitorNames = [""]
        };
        PopulateRuleHints(vm);
        return View(vm);
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(VisitRequestFormVM vm)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        if (!LivesInHostel(studentId))
        {
            TempData["Error"] = NoRoomMessage;
            return RedirectToAction("Index");
        }
        PopulateRuleHints(vm);
        var cleanedNames = ValidateVisitRequest(vm, studentId);

        if (vm.VisitorNames == null || vm.VisitorNames.Count == 0)
            vm.VisitorNames = [""];

        if (ModelState.IsValid)
        {
            var req = new VisitRequest
            {
                StudentId = studentId,
                VisitDate = vm.VisitDate,
                ArrivalTime = vm.ArrivalTime,
                ContactPhone = vm.ContactPhone.Trim(),
                Status = "Pending",
                QRToken = $"VP-{Guid.NewGuid().ToString("N")[..12].ToUpper()}",
                CreatedAt = DateTime.Now,
                Visitors = cleanedNames.Select(n => new Visitor { Name = n }).ToList()
            };

            db.VisitRequests.Add(req);
            db.SaveChanges();

            TempData["Info"] = $"Visitor request #{req.Id} submitted for approval ({cleanedNames.Count} visitor(s)).";
            return RedirectToAction("Index");
        }

        return View(vm);
    }

    // =========================================================================
    // STUDENT: Update & Cancel Visitor Request
    // =========================================================================
    [Authorize(Roles = "Student")]
    public IActionResult Edit(int id)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var req = db.VisitRequests
            .Include(v => v.Visitors)
            .FirstOrDefault(v => v.Id == id && v.StudentId == studentId);

        if (req == null)
        {
            TempData["Error"] = "Visitor request not found.";
            return RedirectToAction("Index");
        }

        if (req.Status != "Pending")
        {
            TempData["Error"] = $"Only Pending requests can be edited (current status: {req.Status}).";
            return RedirectToAction("Detail", new { id = req.Id });
        }

        var vm = new VisitRequestFormVM
        {
            Id = req.Id,
            VisitDate = req.VisitDate,
            ArrivalTime = req.ArrivalTime,
            ContactPhone = req.ContactPhone,
            VisitorNames = req.Visitors.Select(x => x.Name).ToList()
        };
        if (vm.VisitorNames.Count == 0) vm.VisitorNames.Add("");
        PopulateRuleHints(vm);
        return View(vm);
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(VisitRequestFormVM vm)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        PopulateRuleHints(vm);

        var req = db.VisitRequests
            .Include(v => v.Visitors)
            .FirstOrDefault(v => v.Id == vm.Id && v.StudentId == studentId);

        if (req == null)
        {
            TempData["Error"] = "Visitor request not found.";
            return RedirectToAction("Index");
        }

        if (req.Status != "Pending")
        {
            TempData["Error"] = $"Only Pending requests can be edited (current status: {req.Status}).";
            return RedirectToAction("Detail", new { id = req.Id });
        }

        var cleanedNames = ValidateVisitRequest(vm, studentId, excludeRequestId: req.Id);
        if (vm.VisitorNames == null || vm.VisitorNames.Count == 0)
            vm.VisitorNames = [""];

        if (ModelState.IsValid)
        {
            req.VisitDate = vm.VisitDate;
            req.ArrivalTime = vm.ArrivalTime;
            req.ContactPhone = vm.ContactPhone.Trim();

            db.Visitors.RemoveRange(req.Visitors);
            req.Visitors = cleanedNames.Select(n => new Visitor { Name = n }).ToList();

            db.SaveChanges();
            TempData["Info"] = $"Visitor request #{req.Id} updated.";
            return RedirectToAction("Detail", new { id = req.Id });
        }

        return View(vm);
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Cancel(int id)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var req = db.VisitRequests.FirstOrDefault(v => v.Id == id && v.StudentId == studentId);

        if (req == null)
        {
            TempData["Error"] = "Visitor request not found.";
            return RedirectToAction("Index");
        }

        if (req.Status != "Pending" && req.Status != "Approved")
        {
            TempData["Error"] = $"Cannot cancel a request with status '{req.Status}'.";
            return RedirectToAction("Index");
        }

        req.Status = "Cancelled";
        db.SaveChanges();
        TempData["Info"] = $"Visitor request #{req.Id} has been cancelled.";
        return RedirectToAction("Index");
    }

    // =========================================================================
    // SHARED: View Visit Detail & QR Code Image
    // =========================================================================
    public IActionResult Detail(int id)
    {
        var req = db.VisitRequests
            .Include(v => v.Student)
            .Include(v => v.Visitors)
            .FirstOrDefault(v => v.Id == id);

        if (req == null)
        {
            TempData["Error"] = "Visitor request not found.";
            return RedirectToAction(User.IsInRole("Admin") ? "Manage" : "Index");
        }

        if (User.IsInRole("Student") && req.StudentId != BillingVisitorHelper.GetUserId(User))
            return Forbid();

        return View(req);
    }

    public IActionResult QrImage(int id)
    {
        var req = db.VisitRequests.FirstOrDefault(v => v.Id == id);
        if (req == null) return NotFound();

        if (User.IsInRole("Student") && req.StudentId != BillingVisitorHelper.GetUserId(User))
            return Forbid();

        byte[] png = BillingVisitorHelper.GenerateQrCodePng(req.QRToken);
        return File(png, "image/png");
    }

    // =========================================================================
    // ADMIN: Approve / Reject Visitor Requests & Email QR Code Pass
    // =========================================================================
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Manage(string? search, string? status, int page = 1)
    {
        if (page < 1) page = 1;
        await automation.ExpireNoShowVisitsAsync();

        search = search?.Trim() ?? "";
        var query = db.VisitRequests
            .Include(v => v.Student)
            .Include(v => v.Visitors)
            .AsQueryable();

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(v =>
                v.Student.Name.Contains(search) ||
                v.Student.StudentNo.Contains(search) ||
                v.QRToken.Contains(search) ||
                v.Visitors.Any(vis => vis.Name.Contains(search)));
        }

        if (!string.IsNullOrEmpty(status) && status != "All")
            query = query.Where(v => v.Status == status);

        // Show Pending first by default, then newest
        var list = query
            .OrderBy(v => v.Status == "Pending" ? 0 : 1)
            .ThenByDescending(v => v.VisitDate)
            .ThenByDescending(v => v.Id)
            .ToPagedList(page, PageSize);

        ViewBag.Search = search;
        ViewBag.Status = status ?? "All";

        if (Request.IsAjax())
            return PartialView("_AdminVisitManageList", list);

        return View(list);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Approve(int id)
    {
        var req = db.VisitRequests
            .Include(v => v.Student)
            .Include(v => v.Visitors)
            .FirstOrDefault(v => v.Id == id);

        if (req == null)
        {
            TempData["Error"] = "Visitor request not found.";
            return RedirectToAction("Manage");
        }

        if (req.Status != "Pending")
        {
            TempData["Error"] = $"Only Pending requests can be approved (current: {req.Status}).";
            return RedirectToAction("Manage");
        }

        // The student may have checked out since they registered the visit
        if (!LivesInHostel(req.StudentId))
        {
            TempData["Error"] = $"Can't approve: {req.Student.Name} no longer lives in the hostel. Reject this request instead.";
            return RedirectToAction("Manage");
        }

        req.Status = "Approved";
        db.SaveChanges();

        // Generate & email QR Code Visitor Pass (Practical 08 cid attachment pattern)
        byte[] qrPng = BillingVisitorHelper.GenerateQrCodePng(req.QRToken);
        string visitorListHtml = string.Join("", req.Visitors.Select(v => $"<li>{System.Net.WebUtility.HtmlEncode(v.Name)}</li>"));

        using var mail = new MailMessage();
        mail.To.Add(new MailAddress(req.Student.Email, req.Student.Name));
        mail.Subject = $"[Visitor Pass Approved] Visit on {req.VisitDate:dd MMM yyyy} (#{req.Id})";
        mail.IsBodyHtml = true;

        using var qrStream = new MemoryStream(qrPng);
        var att = new Attachment(qrStream, $"VisitorPass-{req.QRToken}.png", "image/png")
        {
            ContentId = "qrpass"
        };
        mail.Attachments.Add(att);

        mail.Body = $@"
            <p>Dear {System.Net.WebUtility.HtmlEncode(req.Student.Name)},</p>
            <p>Your visitor registration <b>#{req.Id}</b> has been <b style='color:#1e8449;'>APPROVED</b>.</p>
            <ul>
                <li>Visit Date: <b>{req.VisitDate:dd MMM yyyy}</b></li>
                <li>Expected Arrival Time: <b>{req.ArrivalTime:hh\\:mm tt}</b></li>
                <li>Pass Token: <b>{req.QRToken}</b></li>
            </ul>
            <p><b>Registered Visitors:</b></p>
            <ul>{visitorListHtml}</ul>
            <p>Please present this QR Code Pass at the hostel guardhouse entrance upon arrival:</p>
            <img src='cid:qrpass' style='width:200px; height:200px; border:1px solid #333; padding:6px;' />
            <p>Regards,<br/>Hostel Management Office</p>";

        string emailNote = nh.TrySendEmail(mail, out string err)
            ? "QR Visitor Pass emailed to student."
            : $"QR Pass generated (email skipped: {err}).";

        TempData["Info"] = $"Visitor request #{req.Id} approved. {emailNote}";
        return RedirectToAction("Manage");
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Reject(int id)
    {
        var req = db.VisitRequests.FirstOrDefault(v => v.Id == id);
        if (req == null)
        {
            TempData["Error"] = "Visitor request not found.";
            return RedirectToAction("Manage");
        }

        if (req.Status != "Pending")
        {
            TempData["Error"] = $"Only Pending requests can be rejected (current: {req.Status}).";
            return RedirectToAction("Manage");
        }

        req.Status = "Rejected";
        db.SaveChanges();

        TempData["Info"] = $"Visitor request #{req.Id} rejected.";
        return RedirectToAction("Manage");
    }

    // =========================================================================
    // ADMIN: Visitor Log (AJAX Search, Filter, Sort, Paging)
    // =========================================================================
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Log(string? search, string? status, DateOnly? from, DateOnly? to, string? sort, string? dir, int page = 1)
    {
        if (page < 1) page = 1;
        await automation.ExpireNoShowVisitsAsync();

        search = search?.Trim() ?? "";
        var query = db.VisitRequests
            .Include(v => v.Student)
            .Include(v => v.Visitors)
            .AsQueryable();

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(v =>
                v.Student.Name.Contains(search) ||
                v.Student.StudentNo.Contains(search) ||
                v.ContactPhone.Contains(search) ||
                v.QRToken.Contains(search) ||
                v.Visitors.Any(vis => vis.Name.Contains(search)));
        }

        if (!string.IsNullOrEmpty(status) && status != "All")
            query = query.Where(v => v.Status == status);

        if (from.HasValue)
            query = query.Where(v => v.VisitDate >= from.Value);

        if (to.HasValue)
            query = query.Where(v => v.VisitDate <= to.Value);

        bool desc = dir == "des";
        query = (sort, desc) switch
        {
            ("Student", true) => query.OrderByDescending(v => v.Student.Name),
            ("Student", false) => query.OrderBy(v => v.Student.Name),
            ("VisitDate", false) => query.OrderBy(v => v.VisitDate).ThenBy(v => v.ArrivalTime),
            ("VisitDate", true) => query.OrderByDescending(v => v.VisitDate).ThenByDescending(v => v.ArrivalTime),
            ("Status", true) => query.OrderByDescending(v => v.Status),
            ("Status", false) => query.OrderBy(v => v.Status),
            _ => query.OrderByDescending(v => v.VisitDate).ThenByDescending(v => v.Id)
        };

        var list = query.ToPagedList(page, PageSize);

        ViewBag.Search = search;
        ViewBag.Status = status ?? "All";
        ViewBag.From = from?.ToString("yyyy-MM-dd") ?? "";
        ViewBag.To = to?.ToString("yyyy-MM-dd") ?? "";
        ViewBag.Sort = sort ?? "";
        ViewBag.Dir = dir ?? "";

        if (Request.IsAjax())
            return PartialView("_VisitorLogList", list);

        return View(list);
    }

    // =========================================================================
    // ADMIN: QR Code Visitor Pass Entrance Scanner
    // =========================================================================
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Scan()
    {
        await automation.ExpireNoShowVisitsAsync();

        var today = DateOnly.FromDateTime(DateTime.Today);
        ViewBag.TodayApproved = db.VisitRequests
            .Include(v => v.Student)
            .Include(v => v.Visitors)
            .Where(v => v.VisitDate == today && v.Status == "Approved")
            .OrderBy(v => v.ArrivalTime)
            .ToList();

        return View(new ScanQrVM());
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Scan(ScanQrVM vm)
    {
        await automation.ExpireNoShowVisitsAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);

        if (ModelState.IsValid)
        {
            string token = vm.QRToken.Trim();
            var req = db.VisitRequests
                .Include(v => v.Student)
                .Include(v => v.Visitors)
                .FirstOrDefault(v => v.QRToken == token);

            if (req == null)
            {
                vm.ScanSuccess = false;
                vm.ScanMessage = $"Invalid QR Pass Token '{token}'. No matching visit request found.";
            }
            else if (req.Status == "Arrived")
            {
                vm.ScanSuccess = false;
                vm.VerifiedRequest = req;
                vm.ScanMessage = $"Pass already checked in on {req.ArrivedAt:dd MMM yyyy, hh:mm tt}.";
            }
            else if (req.Status != "Approved")
            {
                vm.ScanSuccess = false;
                vm.VerifiedRequest = req;
                vm.ScanMessage = $"Pass cannot be used. Current status is '{req.Status}'.";
            }
            else if (req.VisitDate != today)
            {
                vm.ScanSuccess = false;
                vm.VerifiedRequest = req;
                vm.ScanMessage = $"Pass is only valid on {req.VisitDate:dd MMM yyyy} (today is {today:dd MMM yyyy}).";
            }
            else
            {
                req.Status = "Arrived";
                req.ArrivedAt = DateTime.Now;
                db.SaveChanges();

                vm.ScanSuccess = true;
                vm.VerifiedRequest = req;
                vm.ScanMessage = $"Entrance verified! {req.Visitors.Count} visitor(s) checked in for {req.Student.Name}.";
            }
        }

        ViewBag.TodayApproved = db.VisitRequests
            .Include(v => v.Student)
            .Include(v => v.Visitors)
            .Where(v => v.VisitDate == today && v.Status == "Approved")
            .OrderBy(v => v.ArrivalTime)
            .ToList();

        return View(vm);
    }
}

