using System.Globalization;
using System.Net.Mail;
using StudentHostelSystem.Models;
using StudentHostelSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

[Authorize]
public class BillingController(
    DB db,
    BillingVisitorHelper nh,
    PayPalService payPal,
    HostelAutomationService automation) : Controller
{
    private const int PageSize = 8;

    // =========================================================================
    // STUDENT: Bill Listing & Detail
    // =========================================================================
    [Authorize(Roles = "Student")]
    public IActionResult Index(string? status, int page = 1)
    {
        if (page < 1) page = 1;
        int studentId = BillingVisitorHelper.GetUserId(User);

        var query = db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .Include(b => b.Payment)
            .Where(b => b.Application.StudentId == studentId);

        if (!string.IsNullOrEmpty(status) && status != "All")
        {
            query = query.Where(b => b.Status == status);
        }

        var list = query
            .OrderByDescending(b => b.BillingMonth)
            .ThenByDescending(b => b.Id)
            .ToPagedList(page, PageSize);

        ViewBag.Status = status ?? "All";
        ViewBag.TotalUnpaid = db.Bills
            .Where(b => b.Application.StudentId == studentId && b.Status != "Paid")
            .Sum(b => (decimal?)(b.Amount + b.LateFine)) ?? 0m;

        if (Request.IsAjax())
            return PartialView("_StudentBillList", list);

        return View(list);
    }

    [Authorize(Roles = "Student")]
    public IActionResult Detail(int id)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .Include(b => b.Payment)
            .FirstOrDefault(b => b.Id == id && b.Application.StudentId == studentId);

        if (bill == null)
        {
            TempData["Error"] = "Bill not found.";
            return RedirectToAction("Index");
        }

        return View(bill);
    }

    // =========================================================================
    // STUDENT: PayPal Sandbox Payment & PDF E-Receipt Email
    // =========================================================================
    [Authorize(Roles = "Student")]
    public IActionResult Pay(int id)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(b => b.Id == id && b.Application.StudentId == studentId);

        if (bill == null)
        {
            TempData["Error"] = "Bill not found.";
            return RedirectToAction("Index");
        }

        if (bill.Status == "Paid")
        {
            TempData["Info"] = "This bill has already been paid.";
            return RedirectToAction("Detail", new { id = bill.Id });
        }

        var vm = new PayBillVM
        {
            Bill = bill,
            IsPayPalConfigured = payPal.IsConfigured,
            PayPalClientId = payPal.ClientId,
            Currency = payPal.Currency
        };

        return View(vm);
    }

    // Redirect flow: send the student to the PayPal Sandbox website
    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartPayPal(int id)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = await db.Bills
            .Include(b => b.Application)
            .FirstOrDefaultAsync(b => b.Id == id && b.Application.StudentId == studentId);

        if (bill == null || bill.Status == "Paid")
        {
            TempData["Error"] = "Invalid or already paid bill.";
            return RedirectToAction("Index");
        }

        if (!payPal.IsConfigured)
        {
            TempData["Error"] = "PayPal Sandbox is not set up yet (add PAYPAL_CLIENT_ID and PAYPAL_SECRET to the .env file).";
            return RedirectToAction("Pay", new { id });
        }

        try
        {
            string returnUrl = Url.Action("PayPalReturn", "Billing", new { billId = bill.Id }, Request.Scheme)!;
            string cancelUrl = Url.Action("PayPalCancel", "Billing", new { billId = bill.Id }, Request.Scheme)!;

            var (_, approveUrl) = await payPal.CreateRedirectOrderAsync(
                bill.Amount + bill.LateFine,
                $"BILL-{bill.Id}",
                $"Hostel Bill {bill.BillingMonth} - Room {bill.Application.RoomId}",
                returnUrl,
                cancelUrl);

            return Redirect(approveUrl);
        }
        catch (Exception ex)
        {
            TempData["Error"] = $"Could not start PayPal checkout: {ex.Message}";
            return RedirectToAction("Pay", new { id });
        }
    }

    // PayPal sends the student back here after approving payment (token = PayPal order id)
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> PayPalReturn(int billId, string token)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = await db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefaultAsync(b => b.Id == billId && b.Application.StudentId == studentId);

        if (bill == null)
        {
            TempData["Error"] = "Bill not found.";
            return RedirectToAction("Index");
        }

        if (bill.Status == "Paid")
            return RedirectToAction("Detail", new { id = bill.Id });

        var (success, transactionId, error) = await payPal.CaptureOrderAsync(token);
        if (!success)
        {
            TempData["Error"] = $"Payment was not completed: {error}";
            return RedirectToAction("Pay", new { id = bill.Id });
        }

        string emailStatus = await CompleteBillPaymentAsync(bill, transactionId);
        TempData["Info"] = $"Payment successful! PayPal Transaction ID: {transactionId}. {emailStatus}";
        return RedirectToAction("Detail", new { id = bill.Id });
    }

    [Authorize(Roles = "Student")]
    public IActionResult PayPalCancel(int billId)
    {
        TempData["Error"] = "PayPal payment was cancelled. Your bill remains unpaid.";
        return RedirectToAction("Pay", new { id = billId });
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    public async Task<IActionResult> CreatePayPalOrder(int billId)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = await db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Room)
            .FirstOrDefaultAsync(b => b.Id == billId && b.Application.StudentId == studentId);

        if (bill == null || bill.Status == "Paid")
            return BadRequest(new { error = "Invalid or already paid bill." });

        if (!payPal.IsConfigured)
            return BadRequest(new { error = "PayPal Sandbox is not set up yet (add PAYPAL_CLIENT_ID and PAYPAL_SECRET to the .env file)." });

        try
        {
            decimal total = bill.Amount + bill.LateFine;
            string orderId = await payPal.CreateOrderAsync(
                total,
                $"BILL-{bill.Id}",
                $"Hostel Bill {bill.BillingMonth} - Room {bill.Application.RoomId}");

            return Json(new { orderId });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    public async Task<IActionResult> CapturePayPalOrder(int billId, string orderId)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = await db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefaultAsync(b => b.Id == billId && b.Application.StudentId == studentId);

        if (bill == null || bill.Status == "Paid")
            return BadRequest(new { error = "Invalid or already paid bill." });

        var (success, transactionId, error) = await payPal.CaptureOrderAsync(orderId);
        if (!success)
            return BadRequest(new { error });

        string emailStatus = await CompleteBillPaymentAsync(bill, transactionId);
        TempData["Info"] = $"Payment successful! Transaction ID: {transactionId}. {emailStatus}";

        return Json(new { ok = true, redirectUrl = Url.Action("Detail", new { id = bill.Id }) });
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SimulateSandboxPay(int id)
    {
        int studentId = BillingVisitorHelper.GetUserId(User);
        var bill = await db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefaultAsync(b => b.Id == id && b.Application.StudentId == studentId);

        if (bill == null)
        {
            TempData["Error"] = "Bill not found.";
            return RedirectToAction("Index");
        }

        if (bill.Status == "Paid")
        {
            TempData["Info"] = "This bill is already paid.";
            return RedirectToAction("Detail", new { id = bill.Id });
        }

        // Simulated payment is only a fallback for when PayPal Sandbox keys are not set up.
        // Once PayPal is configured, the bill must be paid through PayPal.
        if (payPal.IsConfigured)
        {
            TempData["Error"] = "Please pay through PayPal.";
            return RedirectToAction("Pay", new { id = bill.Id });
        }

        string txId = $"SB-MOCK-{Guid.NewGuid().ToString("N")[..10].ToUpper()}";
        string emailStatus = await CompleteBillPaymentAsync(bill, txId);
        TempData["Info"] = $"Sandbox payment completed! Transaction ID: {txId}. {emailStatus}";

        return RedirectToAction("Detail", new { id = bill.Id });
    }

    private async Task<string> CompleteBillPaymentAsync(Bill bill, string transactionId)
    {
        decimal total = bill.Amount + bill.LateFine;
        var payment = new Payment
        {
            BillId = bill.Id,
            Amount = total,
            PaidAt = DateTime.Now,
            PayPalTransactionId = transactionId
        };

        bill.Status = "Paid";
        db.Payments.Add(payment);
        await db.SaveChangesAsync();

        // Generate PDF E-Receipt & send via Gmail SMTP (Practical 08)
        var student = bill.Application.Student;
        var roomLabel = $"{bill.Application.Room.Unit.Block.Name} / {bill.Application.Room.Id}";
        byte[] pdfBytes = PdfReceiptGenerator.GeneratePaymentReceipt(
            payment.Id,
            student.Name,
            student.StudentNo,
            student.Email,
            roomLabel,
            bill.BillingMonth,
            bill.DueDate,
            bill.Amount,
            bill.LateFine,
            payment.Amount,
            payment.PaidAt,
            payment.PayPalTransactionId);

        using var mail = new MailMessage();
        mail.To.Add(new MailAddress(student.Email, student.Name));
        mail.Subject = $"[E-Receipt #{payment.Id:D6}] Hostel Payment Confirmation ({bill.BillingMonth})";
        mail.IsBodyHtml = true;
        mail.Body = $@"
            <p>Dear {System.Net.WebUtility.HtmlEncode(student.Name)},</p>
            <p>Thank you for your payment. Your official PDF E-Receipt is attached to this email.</p>
            <ul>
                <li>Receipt No: <b>#{payment.Id:D6}</b></li>
                <li>Billing Month: <b>{bill.BillingMonth}</b></li>
                <li>Room: <b>{System.Net.WebUtility.HtmlEncode(roomLabel)}</b></li>
                <li>Total Paid: <b>RM {payment.Amount:N2}</b></li>
                <li>PayPal Transaction ID: <b>{System.Net.WebUtility.HtmlEncode(payment.PayPalTransactionId)}</b></li>
                <li>Paid At: <b>{payment.PaidAt:dd MMM yyyy, hh:mm tt}</b></li>
            </ul>
            <p>Regards,<br/>Hostel Management Office</p>";

        using var pdfStream = new MemoryStream(pdfBytes);
        mail.Attachments.Add(new Attachment(pdfStream, $"E-Receipt-{bill.BillingMonth}-{payment.Id:D6}.pdf", "application/pdf"));

        if (nh.TrySendEmail(mail, out string emailErr))
            return "E-Receipt PDF emailed to your inbox.";

        return $"E-Receipt PDF is ready for download (email skipped: {emailErr}).";
    }

    // =========================================================================
    // STUDENT: Payment History
    // =========================================================================
    [Authorize(Roles = "Student")]
    public IActionResult PaymentHistory(string? month, int page = 1)
    {
        if (page < 1) page = 1;
        int studentId = BillingVisitorHelper.GetUserId(User);

        var query = db.Payments
            .Include(p => p.Bill).ThenInclude(b => b.Application).ThenInclude(a => a.Room)
            .Where(p => p.Bill.Application.StudentId == studentId);

        if (!string.IsNullOrWhiteSpace(month))
            query = query.Where(p => p.Bill.BillingMonth == month);

        var list = query
            .OrderByDescending(p => p.PaidAt)
            .ToPagedList(page, PageSize);

        ViewBag.Month = month ?? "";
        ViewBag.TotalPaid = db.Payments
            .Where(p => p.Bill.Application.StudentId == studentId)
            .Sum(p => (decimal?)p.Amount) ?? 0m;

        if (Request.IsAjax())
            return PartialView("_StudentPaymentList", list);

        return View(list);
    }

    // =========================================================================
    // SHARED: Download PDF E-Receipt
    // =========================================================================
    public IActionResult DownloadReceipt(int id)
    {
        var payment = db.Payments
            .Include(p => p.Bill).ThenInclude(b => b.Application).ThenInclude(a => a.Student)
            .Include(p => p.Bill).ThenInclude(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(p => p.Id == id);

        if (payment == null)
            return NotFound();

        if (User.IsInRole("Student") && payment.Bill.Application.StudentId != BillingVisitorHelper.GetUserId(User))
            return Forbid();

        var bill = payment.Bill;
        var student = bill.Application.Student;
        var roomLabel = $"{bill.Application.Room.Unit.Block.Name} / {bill.Application.Room.Id}";

        byte[] pdfBytes = PdfReceiptGenerator.GeneratePaymentReceipt(
            payment.Id,
            student.Name,
            student.StudentNo,
            student.Email,
            roomLabel,
            bill.BillingMonth,
            bill.DueDate,
            bill.Amount,
            bill.LateFine,
            payment.Amount,
            payment.PaidAt,
            payment.PayPalTransactionId);

        return File(pdfBytes, "application/pdf", $"E-Receipt-{bill.BillingMonth}-{payment.Id:D6}.pdf");
    }

    // =========================================================================
    // ADMIN: Manage Bills, Generate Monthly Rent Bills & Late Fines
    // =========================================================================
    [Authorize(Roles = "Admin")]
    public IActionResult AdminIndex(string? search, string? status, string? month, string? sort, string? dir, int page = 1)
    {
        if (page < 1) page = 1;
        search = search?.Trim() ?? "";

        var query = db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room)
            .Include(b => b.Payment)
            .AsQueryable();

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(b =>
                b.Application.Student.Name.Contains(search) ||
                b.Application.Student.StudentNo.Contains(search) ||
                b.Application.RoomId.Contains(search));
        }

        if (!string.IsNullOrEmpty(status) && status != "All")
            query = query.Where(b => b.Status == status);

        if (!string.IsNullOrEmpty(month))
            query = query.Where(b => b.BillingMonth == month);

        bool desc = dir == "des";
        query = (sort, desc) switch
        {
            ("Student", true) => query.OrderByDescending(b => b.Application.Student.Name),
            ("Student", false) => query.OrderBy(b => b.Application.Student.Name),
            ("Month", true) => query.OrderByDescending(b => b.BillingMonth),
            ("Month", false) => query.OrderBy(b => b.BillingMonth),
            ("DueDate", true) => query.OrderByDescending(b => b.DueDate),
            ("DueDate", false) => query.OrderBy(b => b.DueDate),
            ("Amount", true) => query.OrderByDescending(b => b.Amount + b.LateFine),
            ("Amount", false) => query.OrderBy(b => b.Amount + b.LateFine),
            ("Status", true) => query.OrderByDescending(b => b.Status),
            ("Status", false) => query.OrderBy(b => b.Status),
            _ => query.OrderByDescending(b => b.Id)
        };

        var list = query.ToPagedList(page, PageSize);

        ViewBag.Search = search;
        ViewBag.Status = status ?? "All";
        ViewBag.Month = month ?? "";
        ViewBag.Sort = sort ?? "";
        ViewBag.Dir = dir ?? "";

        if (Request.IsAjax())
            return PartialView("_AdminBillList", list);

        return View(list);
    }

    [Authorize(Roles = "Admin")]
    public IActionResult GenerateMonthlyBills()
    {
        return View(new GenerateBillsVM());
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult GenerateMonthlyBills(GenerateBillsVM vm)
    {
        if (ModelState.IsValid)
        {
            var monthStart = DateOnly.ParseExact(vm.BillingMonth + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);

            if (vm.DueDate < DateOnly.FromDateTime(DateTime.Today))
            {
                ModelState.AddModelError("DueDate", "Due Date cannot be in the past.");
                return View(vm);
            }
            if (vm.DueDate < monthStart)
            {
                ModelState.AddModelError("DueDate", "Due Date cannot be earlier than the billing month.");
                return View(vm);
            }

            var activeContracts = db.RoomApplications
                .Include(a => a.Room)
                // Everyone still living in the hostel that month (including students waiting for check-out approval)
                .Where(a => (a.Status == AppStatus.CheckedIn || a.Status == AppStatus.CheckOutRequested)
                            && a.StartDate <= monthEnd && a.EndDate >= monthStart)
                .ToList();

            var existingBillAppIds = db.Bills
                .Where(b => b.BillingMonth == vm.BillingMonth)
                .Select(b => b.ApplicationId)
                .ToHashSet();

            int created = 0;
            foreach (var app in activeContracts)
            {
                if (existingBillAppIds.Contains(app.Id)) continue;

                db.Bills.Add(new Bill
                {
                    ApplicationId = app.Id,
                    BillingMonth = vm.BillingMonth,
                    Amount = app.Room.Rent,
                    LateFine = 0m,
                    IssuedAt = DateTime.Now,
                    DueDate = vm.DueDate,
                    Status = "Unpaid"
                });
                created++;
            }

            db.SaveChanges();
            TempData["Info"] = created > 0
                ? $"Generated {created} monthly rent bill(s) for {vm.BillingMonth}."
                : $"No new bills generated: all {activeContracts.Count} active contract(s) already have a bill for {vm.BillingMonth}.";

            return RedirectToAction("AdminIndex");
        }

        return View(vm);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunLateFineCheck()
    {
        var (updated, emailsSent, note) = await automation.RunLateFineAndReminderCheckAsync(sendEmailsForAlreadyOverdue: true);
        string msg = $"Overdue check complete: {updated} bill(s) updated, {emailsSent} reminder email(s) sent.";
        if (!string.IsNullOrEmpty(note))
            msg += $" (Email note: {note})";

        TempData["Info"] = msg;
        return RedirectToAction("AdminIndex");
    }

    // =========================================================================
    // ADMIN: Payment Records & Filtering
    // =========================================================================
    [Authorize(Roles = "Admin")]
    public IActionResult PaymentRecords(string? search, string? month, DateOnly? from, DateOnly? to, string? sort, string? dir, int page = 1)
    {
        if (page < 1) page = 1;
        search = search?.Trim() ?? "";

        var query = db.Payments
            .Include(p => p.Bill).ThenInclude(b => b.Application).ThenInclude(a => a.Student)
            .Include(p => p.Bill).ThenInclude(b => b.Application).ThenInclude(a => a.Room)
            .AsQueryable();

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(p =>
                p.PayPalTransactionId.Contains(search) ||
                p.Bill.Application.Student.Name.Contains(search) ||
                p.Bill.Application.Student.StudentNo.Contains(search));
        }

        if (!string.IsNullOrEmpty(month))
            query = query.Where(p => p.Bill.BillingMonth == month);

        if (from.HasValue)
        {
            var fromDt = from.Value.ToDateTime(TimeOnly.MinValue);
            query = query.Where(p => p.PaidAt >= fromDt);
        }

        if (to.HasValue)
        {
            var toDt = to.Value.ToDateTime(TimeOnly.MaxValue);
            query = query.Where(p => p.PaidAt <= toDt);
        }

        bool desc = dir == "des";
        query = (sort, desc) switch
        {
            ("Student", true) => query.OrderByDescending(p => p.Bill.Application.Student.Name),
            ("Student", false) => query.OrderBy(p => p.Bill.Application.Student.Name),
            ("Month", true) => query.OrderByDescending(p => p.Bill.BillingMonth),
            ("Month", false) => query.OrderBy(p => p.Bill.BillingMonth),
            ("Amount", true) => query.OrderByDescending(p => p.Amount),
            ("Amount", false) => query.OrderBy(p => p.Amount),
            ("PaidAt", false) => query.OrderBy(p => p.PaidAt),
            _ => query.OrderByDescending(p => p.PaidAt)
        };

        var list = query.ToPagedList(page, PageSize);

        ViewBag.Search = search;
        ViewBag.Month = month ?? "";
        ViewBag.From = from?.ToString("yyyy-MM-dd") ?? "";
        ViewBag.To = to?.ToString("yyyy-MM-dd") ?? "";
        ViewBag.Sort = sort ?? "";
        ViewBag.Dir = dir ?? "";
        ViewBag.FilteredTotal = query.Sum(p => (decimal?)p.Amount) ?? 0m;

        if (Request.IsAjax())
            return PartialView("_AdminPaymentList", list);

        return View(list);
    }

    // =========================================================================
    // ADMIN: Charts (Revenue Reports)
    // =========================================================================
    [Authorize(Roles = "Admin")]
    public IActionResult Reports(int? year)
    {
        var allYears = db.Bills
            .Select(b => b.BillingMonth.Substring(0, 4))
            .Distinct()
            .ToList()
            .Select(y => int.TryParse(y, out int yr) ? yr : DateTime.Today.Year)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();

        if (!allYears.Contains(DateTime.Today.Year))
            allYears.Insert(0, DateTime.Today.Year);

        int selectedYear = year ?? allYears.First();
        string yearPrefix = $"{selectedYear}-";

        var yearBills = db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .Include(b => b.Payment)
            .Where(b => b.BillingMonth.StartsWith(yearPrefix))
            .ToList();

        var paidBills = yearBills.Where(b => b.Status == "Paid").ToList();

        var vm = new RevenueReportVM
        {
            SelectedYear = selectedYear,
            AvailableYears = allYears,
            TotalRentCollected = paidBills.Sum(b => b.Amount),
            TotalLateFineCollected = paidBills.Sum(b => b.LateFine),
            TotalCollected = paidBills.Sum(b => b.Amount + b.LateFine),
            TotalPending = yearBills.Where(b => b.Status == "Unpaid").Sum(b => b.Amount + b.LateFine),
            TotalOverdue = yearBills.Where(b => b.Status == "Overdue").Sum(b => b.Amount + b.LateFine),
            PaidCount = paidBills.Count,
            UnpaidCount = yearBills.Count(b => b.Status == "Unpaid"),
            OverdueCount = yearBills.Count(b => b.Status == "Overdue")
        };

        for (int m = 1; m <= 12; m++)
        {
            string mKey = $"{selectedYear}-{m:D2}";
            string mName = new DateTime(selectedYear, m, 1).ToString("MMM");
            var monthPaid = paidBills.Where(b => b.BillingMonth == mKey).ToList();

            vm.MonthLabels.Add(mName);
            vm.MonthlyRentData.Add(monthPaid.Sum(b => b.Amount));
            vm.MonthlyFineData.Add(monthPaid.Sum(b => b.LateFine));
        }

        var byBlock = paidBills
            .GroupBy(b => b.Application.Room.Unit.Block.Name)
            .OrderBy(g => g.Key)
            .ToList();

        foreach (var g in byBlock)
        {
            vm.BlockLabels.Add(g.Key);
            vm.BlockRevenueData.Add(g.Sum(b => b.Amount + b.LateFine));
        }

        return View(vm);
    }
}

