using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Controllers;

// Contract renewal (PIC: Lai Zheng Xiang)
// Student: ask to extend the contract by 6 or 12 months (not past graduation)
// Admin:   approve (the contract end date moves) or reject with a reason
[Authorize]
public class RenewalController(DB db) : Controller
{
    // New end date when a contract ending on "end" is extended by "months"
    // e.g. ends 31 Dec 2027, +6 months -> 30 Jun 2028
    public static DateOnly Extend(DateOnly end, int months) => end.AddDays(1).AddMonths(months).AddDays(-1);

    // Same as Extend, but never past graduation day (a longer renewal just stops there)
    public static DateOnly Extend(DateOnly end, int months, DateOnly graduation) =>
        Extend(end, months) > graduation ? graduation : Extend(end, months);

    // ======================================================================
    // Student
    // ======================================================================

    // The student's current stay with its renewals
    private RoomApplication? CurrentStay() =>
        db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room)
            .Include(a => a.Renewals)
            .FirstOrDefault(a => a.StudentId == User.GetUserId()
                && (a.Status == AppStatus.CheckedIn || a.Status == AppStatus.CheckOutRequested));

    // GET: Renewal
    [Authorize(Roles = "Student")]
    public IActionResult Index()
    {
        ViewBag.Stay = CurrentStay();
        return View(new RenewVM());
    }

    // POST: Renewal
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Index(RenewVM vm)
    {
        var a = CurrentStay();
        if (a == null || a.Status != AppStatus.CheckedIn)
        {
            TempData["Info"] = "You can only renew while you're checked in.";
            return RedirectToAction(nameof(Index));
        }

        if (a.Renewals.Any(n => n.Status == "Pending"))
        {
            TempData["Info"] = "You already have a renewal request waiting for approval.";
            return RedirectToAction(nameof(Index));
        }

        if (ModelState.IsValid("Months") && vm.Months is not (6 or 12))
        {
            ModelState.AddModelError("Months", "Choose 6 or 12 months.");
        }

        // Nothing to renew if the contract already runs until graduation
        if (ModelState.IsValid && a.EndDate >= a.Student.GraduationDate)
        {
            ModelState.AddModelError("Months",
                $"Your contract already runs until your graduation date ({a.Student.GraduationDate:d MMM yyyy}).");
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Stay = a;
            return View(vm);
        }

        db.ContractRenewals.Add(new ContractRenewal
        {
            ApplicationId = a.Id,
            NewEndDate = Extend(a.EndDate, vm.Months!.Value, a.Student.GraduationDate),
            Status = "Pending",
            RequestedAt = DateTime.Now,
        });
        db.SaveChanges();

        TempData["Info"] = "Renewal request sent. The hostel office will review it.";
        return RedirectToAction(nameof(Index));
    }

    // POST: Renewal/Cancel/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Cancel(int id)
    {
        var n = db.ContractRenewals.Include(n => n.Application)
            .FirstOrDefault(n => n.Id == id && n.Application.StudentId == User.GetUserId());

        if (n == null || n.Status != "Pending")
        {
            TempData["Info"] = "Only a pending renewal request can be cancelled.";
        }
        else
        {
            n.Status = "Cancelled";
            db.SaveChanges();
            TempData["Info"] = "Renewal request cancelled.";
        }

        return RedirectToAction(nameof(Index));
    }

    // ======================================================================
    // Admin
    // ======================================================================

    // GET: Renewal/Manage?status=Pending
    [Authorize(Roles = "Admin")]
    public IActionResult Manage(string? status = "Pending")
    {
        var q = db.ContractRenewals
            .Include(n => n.Application).ThenInclude(a => a.Student)
            .AsQueryable();

        // "All" = no status filter (an empty value would fall back to the default)
        if (!string.IsNullOrEmpty(status) && status != "All") q = q.Where(n => n.Status == status);

        ViewBag.Status = status ?? "";
        return View(q.OrderByDescending(n => n.RequestedAt).ToList());
    }

    // POST: Renewal/Approve/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult Approve(int id)
    {
        var n = db.ContractRenewals.Include(n => n.Application).FirstOrDefault(n => n.Id == id);

        if (n == null || n.Status != "Pending")
        {
            TempData["Info"] = "Only pending renewals can be approved.";
        }
        else if (n.Application.Status != AppStatus.CheckedIn)
        {
            TempData["Info"] = "Can't approve: the student is no longer checked in.";
        }
        else
        {
            // Both changes are saved together by one SaveChanges()
            n.Status = "Approved";
            n.Application.EndDate = n.NewEndDate;
            db.SaveChanges();
            TempData["Info"] = $"Renewal approved. Room {n.Application.RoomId} contract now ends on {n.NewEndDate:d MMM yyyy}.";
        }

        return RedirectToAction(nameof(Manage));
    }

    // POST: Renewal/Reject
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult Reject(RejectVM vm)
    {
        var n = db.ContractRenewals.Find(vm.Id);
        if (n == null || n.Status != "Pending")
        {
            TempData["Info"] = "Only pending renewals can be rejected.";
        }
        else if (!ModelState.IsValid)
        {
            TempData["Info"] = "Enter a reason (up to 200 characters) to reject a renewal.";
        }
        else
        {
            n.Status = "Rejected";
            n.RejectReason = vm.Reason!.Trim();
            db.SaveChanges();
            TempData["Info"] = "Renewal rejected.";
        }

        return RedirectToAction(nameof(Manage));
    }
}
