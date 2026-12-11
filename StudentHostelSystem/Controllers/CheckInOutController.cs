using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Controllers;

// Check-in and check-out (PIC: Lai Zheng Xiang)
// Admin:   see who is ready to check in / waiting to check out, confirm key collected, approve check-out
// Student: request check-out
[Authorize]
public class CheckInOutController(DB db) : Controller
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    // ======================================================================
    // Admin
    // ======================================================================

    // GET: CheckInOut
    [Authorize(Roles = "Admin")]
    public IActionResult Index()
    {
        var list = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room)
            .Where(a => a.Status == AppStatus.Signed || a.Status == AppStatus.CheckOutRequested)
            .OrderBy(a => a.StartDate)
            .ToList();

        ViewBag.CheckIns = list.Where(a => a.Status == AppStatus.Signed).ToList();
        ViewBag.CheckOuts = list.Where(a => a.Status == AppStatus.CheckOutRequested).ToList();
        return View();
    }

    // POST: CheckInOut/CheckIn/5   (the student collected the key)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult CheckIn(int id, string? returnUrl)
    {
        var a = db.RoomApplications.Find(id);
        if (a == null || a.Status != AppStatus.Signed)
        {
            TempData["Info"] = "Only students who signed their agreement can check in.";
        }
        else if (Today < a.StartDate)
        {
            TempData["Info"] = $"Check-in for Room {a.RoomId} opens on {a.StartDate:d MMM yyyy} (contract start date).";
        }
        else
        {
            a.Status = AppStatus.CheckedIn;
            a.CheckInAt = DateTime.Now;
            db.SaveChanges();
            TempData["Info"] = $"Checked in: key for Room {a.RoomId} collected.";
        }

        return Back(returnUrl);
    }

    // POST: CheckInOut/ApproveCheckOut/5   (room inspected, key returned)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult ApproveCheckOut(int id, string? returnUrl)
    {
        var a = db.RoomApplications.Find(id);
        if (a == null || a.Status != AppStatus.CheckOutRequested)
        {
            TempData["Info"] = "This student hasn't requested check-out.";
        }
        else if (UnpaidAmount(a.Id) is var owed && owed > 0)
        {
            // Module 6: bills of this stay must be paid before the student leaves
            TempData["Info"] = $"Can't approve check-out yet: the student still owes RM {owed:N2} in hostel bills. They need to pay first (My Bills).";
        }
        else
        {
            a.Status = AppStatus.CheckedOut;
            a.CheckOutAt = DateTime.Now;

            // Module 7: visitor passes for days after they leave are no longer valid
            foreach (var v in db.VisitRequests.Where(v => v.StudentId == a.StudentId
                         && (v.Status == "Pending" || v.Status == "Approved") && v.VisitDate >= Today))
            {
                v.Status = "Cancelled";
            }
            db.SaveChanges();
            TempData["Info"] = $"Check-out approved. The bed in Room {a.RoomId} is free again.";
        }

        return Back(returnUrl);
    }

    // Unpaid rent + late fines of one stay
    private decimal UnpaidAmount(int applicationId) =>
        db.Bills.Where(b => b.ApplicationId == applicationId && b.Status != "Paid")
            .Sum(b => (decimal?)(b.Amount + b.LateFine)) ?? 0;

    private IActionResult Back(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));

    // ======================================================================
    // Student
    // ======================================================================

    // The student's current stay (checked in, or waiting to check out)
    private RoomApplication? CurrentStay() =>
        db.RoomApplications
            .Include(a => a.Room).ThenInclude(r => r.Unit).ThenInclude(u => u.Block)
            .FirstOrDefault(a => a.StudentId == User.GetUserId()
                && (a.Status == AppStatus.CheckedIn || a.Status == AppStatus.CheckOutRequested));

    // GET: CheckInOut/Request
    [Authorize(Roles = "Student")]
    [ActionName("Request")]
    public IActionResult RequestPage()
    {
        return View("Request", CurrentStay());
    }

    // POST: CheckInOut/Request
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    [ActionName("Request")]
    public IActionResult RequestCheckOut()
    {
        var a = CurrentStay();
        if (a == null || a.Status != AppStatus.CheckedIn)
        {
            TempData["Info"] = "You can only request check-out while you're checked in.";
            return RedirectToAction("Request");
        }

        a.Status = AppStatus.CheckOutRequested;

        // A renewal that is still waiting makes no sense once they leave
        foreach (var n in db.ContractRenewals.Where(n => n.ApplicationId == a.Id && n.Status == "Pending"))
        {
            n.Status = "Cancelled";
        }

        // Same for a room swap that hasn't finished
        foreach (var s in db.RoomSwaps.Where(s => (s.Status == "Pending" || s.Status == "Accepted")
                     && (s.RequesterId == a.StudentId || s.TargetStudentId == a.StudentId)))
        {
            s.Status = "Cancelled";
        }

        db.SaveChanges();
        TempData["Info"] = "Check-out requested. Return your key at the hostel office; we'll inspect the room and confirm.";
        return RedirectToAction("Request");
    }
}
