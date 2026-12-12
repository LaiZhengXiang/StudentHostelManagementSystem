using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Room applications (PIC: Lai Zheng Xiang)
// Student: apply, see my application, cancel, e-sign the agreement
// Admin:   list applications, view detail, approve (emails PDF offer letter) or reject
// Both:    download the offer letter PDF and see the signature
[Authorize]
public class ApplicationController(DB db, Helper hp, IWebHostEnvironment env) : Controller
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    // Start date must be within the next 90 days
    private const int MaxDaysAhead = 90;

    // Contract end = start + 6 or 12 months, minus 1 day
    // e.g. 1 Jan 2027 + 12 months -> 31 Dec 2027
    public static DateOnly EndDate(DateOnly start, int months) => start.AddMonths(months).AddDays(-1);

    // Same as EndDate, but a contract never runs past the student's graduation day
    public static DateOnly EndDate(DateOnly start, int months, DateOnly graduation) =>
        EndDate(start, months) > graduation ? graduation : EndDate(start, months);

    // The student's open application (Pending ... CheckOutRequested), or null
    private RoomApplication? ActiveApplication(int studentId) =>
        db.RoomApplications.FirstOrDefault(a => a.StudentId == studentId && AppStatus.Active.Contains(a.Status));

    // Shared by GET and POST: can this student apply for this room right now?
    // Returns null when OK, or a redirect that explains why not.
    private IActionResult? CheckCanApply(Student student, RoomCardVM? room)
    {
        if (room == null)
        {
            TempData["Info"] = "That room isn't available.";
            return RedirectToAction("Rooms", "Hostel");
        }

        var active = ActiveApplication(student.Id);
        if (active != null)
        {
            TempData["Info"] = $"You already have an application for Room {active.RoomId}. You can only have one at a time.";
            return RedirectToAction(nameof(Index));
        }

        if (room.BedsLeft <= 0)
        {
            TempData["Info"] = $"Sorry, Room {room.Id} is now full. Please choose another room.";
            return RedirectToAction("Rooms", "Hostel");
        }

        return null;
    }

    // Data the Apply page shows next to the form
    private void LoadApplyPage(Student student, RoomCardVM room)
    {
        ViewBag.Room = room;
        ViewBag.Graduation = student.GraduationDate;
        ViewBag.MinStart = Today;
        ViewBag.MaxStart = Today.AddDays(MaxDaysAhead);
    }

    // GET: Application/Apply/A-03-01-A
    [Authorize(Roles = "Student")]
    public IActionResult Apply(string id)
    {
        var student = db.Students.Find(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        var room = HostelController.RoomsFor(db, student.Gender).FirstOrDefault(r => r.Id == id);
        var stop = CheckCanApply(student, room);
        if (stop != null) return stop;

        LoadApplyPage(student, room!);
        return View(new ApplyVM { RoomId = id });
    }

    // POST: Application/Apply
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Apply(ApplyVM vm)
    {
        var student = db.Students.Find(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        // Check again: the room may have filled up while the student was on the form
        var room = HostelController.RoomsFor(db, student.Gender).FirstOrDefault(r => r.Id == vm.RoomId);
        var stop = CheckCanApply(student, room);
        if (stop != null) return stop;

        if (ModelState.IsValid("StartDate"))
        {
            if (vm.StartDate < Today)
            {
                ModelState.AddModelError("StartDate", "Start date can't be in the past.");
            }
            else if (vm.StartDate > Today.AddDays(MaxDaysAhead))
            {
                ModelState.AddModelError("StartDate", $"Start date must be within the next {MaxDaysAhead} days.");
            }
        }

        if (ModelState.IsValid("Months") && vm.Months is not (6 or 12))
        {
            ModelState.AddModelError("Months", "Choose 6 or 12 months.");
        }

        // Rule from the spec: the contract can't go past the graduation date.
        // A longer contract just stops on graduation day, but the stay must start before it.
        if (ModelState.IsValid && vm.StartDate >= student.GraduationDate)
        {
            ModelState.AddModelError("StartDate",
                $"Start date must be before your graduation date ({student.GraduationDate:d MMM yyyy}).");
        }

        if (!ModelState.IsValid)
        {
            LoadApplyPage(student, room!);
            return View(vm);
        }

        db.RoomApplications.Add(new RoomApplication
        {
            StudentId = student.Id,
            RoomId = room!.Id,
            StartDate = vm.StartDate!.Value,
            EndDate = EndDate(vm.StartDate.Value, vm.Months!.Value, student.GraduationDate),
            AppliedAt = DateTime.Now,
            Status = AppStatus.Pending,
        });
        db.SaveChanges();

        TempData["Info"] = $"Application sent for Room {room.Id}. We'll let you know once the hostel office reviews it.";
        return RedirectToAction(nameof(Index));
    }

    // GET: Application  ("My Application")
    [Authorize(Roles = "Student")]
    public IActionResult Index()
    {
        var studentId = User.GetUserId();

        var apps = db.RoomApplications
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .Where(a => a.StudentId == studentId)
            .OrderByDescending(a => a.AppliedAt)
            .ToList();

        return View(apps);
    }

    // POST: Application/Cancel/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Cancel(int id)
    {
        // Only the student's own application, and only before check-in
        var a = db.RoomApplications.FirstOrDefault(a => a.Id == id && a.StudentId == User.GetUserId());
        if (a == null)
        {
            TempData["Info"] = "Application not found.";
        }
        else if (!AppStatus.CanCancel.Contains(a.Status))
        {
            TempData["Info"] = "This application can't be cancelled any more.";
        }
        else
        {
            a.Status = AppStatus.Cancelled;
            db.SaveChanges();
            TempData["Info"] = $"Your application for Room {a.RoomId} has been cancelled.";
        }

        return RedirectToAction(nameof(Index));
    }

    // ======================================================================
    // E-signature (Student)
    // ======================================================================

    // Signatures are private, so they are kept outside wwwroot (no public URL)
    private string SignatureFolder => Path.Combine(env.ContentRootPath, "App_Data", "signatures");

    // GET: Application/Sign/5
    [Authorize(Roles = "Student")]
    public IActionResult Sign(int id)
    {
        var a = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(a => a.Id == id && a.StudentId == User.GetUserId());

        if (a == null || a.Status != AppStatus.Approved)
        {
            TempData["Info"] = "There's no agreement waiting for your signature.";
            return RedirectToAction(nameof(Index));
        }

        ViewBag.App = a;
        return View(new SignVM { Id = id });
    }

    // POST: Application/Sign
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Sign(SignVM vm)
    {
        var a = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(a => a.Id == vm.Id && a.StudentId == User.GetUserId());

        if (a == null || a.Status != AppStatus.Approved)
        {
            TempData["Info"] = "There's no agreement waiting for your signature.";
            return RedirectToAction(nameof(Index));
        }

        if (!vm.Agree)
        {
            ModelState.AddModelError("Agree", "Tick the box to agree to the terms.");
        }

        // The signature box sends a PNG picture as text: "data:image/png;base64,iVBOR..."
        const string prefix = "data:image/png;base64,";
        Image<Rgba32>? picture = null;
        if (string.IsNullOrEmpty(vm.Signature) || !vm.Signature.StartsWith(prefix) || vm.Signature.Length > 400_000)
        {
            ModelState.AddModelError("Signature", "Please sign in the box.");
        }
        else
        {
            try
            {
                picture = Image.Load<Rgba32>(Convert.FromBase64String(vm.Signature[prefix.Length..]));

                // Count the pixels that have ink, so an empty box can't be sent
                var ink = 0;
                picture.ProcessPixelRows(rows =>
                {
                    for (var y = 0; y < rows.Height; y++)
                        foreach (var px in rows.GetRowSpan(y))
                            if (px.A > 0) ink++;
                });
                if (ink < 150)
                {
                    ModelState.AddModelError("Signature", "Your signature is too short. Please sign in the box.");
                }
            }
            catch (Exception)
            {
                ModelState.AddModelError("Signature", "Please sign in the box.");
            }
        }

        if (!ModelState.IsValid)
        {
            picture?.Dispose();
            ViewBag.App = a;
            return View(vm);
        }

        // Save it again with ImageSharp, so only a clean PNG is ever stored
        Directory.CreateDirectory(SignatureFolder);
        var file = Guid.NewGuid().ToString("n") + ".png";
        using (var img = picture!)
        {
            img.SaveAsPng(Path.Combine(SignatureFolder, file));
        }

        a.SignatureURL = file;
        a.SignedAt = DateTime.Now;
        a.Status = AppStatus.Signed;
        db.SaveChanges();

        TempData["Info"] = $"Agreement signed. Collect your key at the hostel office from {a.StartDate:d MMM yyyy}.";
        return RedirectToAction(nameof(Index));
    }

    // ======================================================================
    // Offer letter PDF + signature picture (Student: own only, Admin: any)
    // ======================================================================

    // The application, only if this user may see it
    private RoomApplication? LoadForViewer(int id)
    {
        var a = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(a => a.Id == id);

        if (a == null) return null;
        if (User.IsInRole("Admin") || a.StudentId == User.GetUserId()) return a;
        return null;
    }

    private byte[]? ReadSignature(RoomApplication a)
    {
        if (string.IsNullOrEmpty(a.SignatureURL)) return null;
        var path = Path.Combine(SignatureFolder, Path.GetFileName(a.SignatureURL));
        return System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null;
    }

    // The letter exists from approval onwards (not for Pending / Rejected / Cancelled)
    private static bool HasLetter(RoomApplication a) => a.ApprovedAt != null;

    // GET: Application/OfferLetter/5  -> opens the PDF in the browser
    public IActionResult OfferLetter(int id)
    {
        var a = LoadForViewer(id);
        if (a == null || !HasLetter(a)) return NotFound();

        var pdf = StudentHostelSystem.OfferLetter.Build(a, ReadSignature(a));
        return File(pdf, "application/pdf");
    }

    // GET: Application/Signature/5  -> the signature PNG
    public IActionResult Signature(int id)
    {
        var a = LoadForViewer(id);
        var png = a == null ? null : ReadSignature(a);
        return png == null ? NotFound() : File(png, "image/png");
    }

    // ======================================================================
    // Admin: review applications
    // ======================================================================

    // GET: Application/Manage?status=Pending&blockId=A&search=ali&page=1
    [Authorize(Roles = "Admin")]
    public IActionResult Manage(string? status = AppStatus.Pending, string? blockId = null, string? search = null, int page = 1)
    {
        var q = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room)
            .AsQueryable();

        // "All" = no status filter (an empty value would fall back to the default)
        if (!string.IsNullOrEmpty(status) && status != "All") q = q.Where(a => a.Status == status);
        if (!string.IsNullOrEmpty(blockId)) q = q.Where(a => a.RoomId.StartsWith(blockId + "-"));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(a => a.Student.Name.Contains(s) || a.Student.StudentNo.Contains(s) || a.RoomId.Contains(s));
        }

        // Pending: oldest first (first come, first served). Others: newest first.
        q = status == AppStatus.Pending ? q.OrderBy(a => a.AppliedAt) : q.OrderByDescending(a => a.AppliedAt);

        if (page < 1) page = 1;
        var model = q.ToPagedList(page, 10);
        if (page > model.PageCount && model.PageCount > 0) model = q.ToPagedList(model.PageCount, 10);

        // Beds already taken in the rooms on this page, so the admin sees if a room is full
        var roomIds = model.Select(a => a.RoomId).Distinct().ToList();
        ViewBag.BedsTaken = db.RoomApplications
            .Where(a => roomIds.Contains(a.RoomId) && AppStatus.TakesBed.Contains(a.Status))
            .GroupBy(a => a.RoomId)
            .ToDictionary(g => g.Key, g => g.Count());

        ViewBag.Status = status ?? "";
        ViewBag.BlockId = blockId ?? "";
        ViewBag.Search = search ?? "";

        if (Request.IsAjax()) return PartialView("_ManageTable", model);

        ViewBag.Blocks = db.Blocks.OrderBy(b => b.Id).ToList();
        ViewBag.Counts = db.RoomApplications.GroupBy(a => a.Status).ToDictionary(g => g.Key, g => g.Count());
        return View(model);
    }

    // GET: Application/Detail/5
    [Authorize(Roles = "Admin")]
    public IActionResult Detail(int id)
    {
        var a = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .Include(a => a.Renewals)
            .FirstOrDefault(a => a.Id == id);

        if (a == null)
        {
            TempData["Info"] = "Application not found.";
            return RedirectToAction(nameof(Manage));
        }

        ViewBag.BedsTaken = db.RoomApplications.Count(x => x.RoomId == a.RoomId && AppStatus.TakesBed.Contains(x.Status));
        return View(a);
    }

    // POST: Application/Approve/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Approve(int id, string? returnUrl)
    {
        var a = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(a => a.Id == id);

        if (a == null || a.Status != AppStatus.Pending)
        {
            TempData["Info"] = "Only pending applications can be approved.";
            return Back(returnUrl);
        }

        // Check the room again: it may have filled up or gone under maintenance since the student applied
        var taken = db.RoomApplications.Count(x => x.RoomId == a.RoomId && AppStatus.TakesBed.Contains(x.Status));
        var capacity = a.Room.Size == "Double" ? 2 : 1;
        if (a.Room.Status != "Available")
        {
            TempData["Info"] = $"Can't approve: Room {a.RoomId} is under maintenance. Reject it or make the room Available first.";
            return Back(returnUrl);
        }
        if (taken >= capacity)
        {
            TempData["Info"] = $"Can't approve: Room {a.RoomId} is already full. Reject this application instead.";
            return Back(returnUrl);
        }

        a.Status = AppStatus.Approved;
        a.ApprovedAt = DateTime.Now;
        db.SaveChanges();

        // Email the PDF offer letter. The approval is already saved, so an email problem doesn't undo it.
        var emailNote = await EmailOfferLetter(a);
        TempData["Info"] = $"Application for Room {a.RoomId} approved. {emailNote}";
        return Back(returnUrl);
    }

    private async Task<string> EmailOfferLetter(RoomApplication a)
    {
        if (!hp.IsEmailConfigured)
        {
            return "Email isn't set up, so no offer letter was sent (the student can still download it).";
        }

        try
        {
            var pdf = StudentHostelSystem.OfferLetter.Build(a, null);
            var link = Url.Action(nameof(Index), "Application", null, Request.Scheme);
            var body = $"""
                <p>Dear {System.Net.WebUtility.HtmlEncode(a.Student.Name)},</p>
                <p>Good news! Your application for <b>Room {a.RoomId}</b> has been <b>approved</b>.</p>
                <p>Contract: {a.StartDate:d MMM yyyy} to {a.EndDate:d MMM yyyy}<br>Monthly rent: RM {a.Room.Rent:N2}</p>
                <p>Your offer letter is attached. To accept it, please <a href="{link}">log in to SHMS</a>
                   and sign your hostel agreement under <i>My Room &gt; My Application</i>.</p>
                <p>SHMS Hostel Office</p>
                """;
            await hp.SendEmailAsync(a.Student.Email, $"Offer letter for Room {a.RoomId}", body, ($"OfferLetter-{a.RoomId}.pdf", pdf));
            return $"Offer letter emailed to {a.Student.Email}.";
        }
        catch (Exception)
        {
            return "The offer letter email could not be sent (the student can still download it).";
        }
    }

    // POST: Application/Reject
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult Reject(RejectVM vm, string? returnUrl)
    {
        var a = db.RoomApplications.Find(vm.Id);
        if (a == null || a.Status != AppStatus.Pending)
        {
            TempData["Info"] = "Only pending applications can be rejected.";
        }
        else if (!ModelState.IsValid)
        {
            TempData["Info"] = "Enter a reason (up to 200 characters) to reject an application.";
        }
        else
        {
            a.Status = AppStatus.Rejected;
            a.RejectReason = vm.Reason!.Trim();
            db.SaveChanges();
            TempData["Info"] = $"Application for Room {a.RoomId} rejected.";
        }

        return Back(returnUrl);
    }

    // Go back to the page the button was on (only pages of this site), or the list
    private IActionResult Back(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Manage));
}
