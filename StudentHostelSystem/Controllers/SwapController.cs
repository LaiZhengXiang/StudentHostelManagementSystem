using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Controllers;

// Room swap between two checked-in students (PIC: Lai Zheng Xiang)
// Flow: student A asks student B -> B accepts (or declines) -> admin approves (or rejects) -> rooms are swapped
// Status: Pending -> Accepted -> Approved   (or Declined / Cancelled / Rejected)
[Authorize]
public class SwapController(DB db) : Controller
{
    // Swaps that are still open (not finished yet)
    private static readonly string[] Open = ["Pending", "Accepted"];

    // A student's checked-in application (the room they live in now)
    private RoomApplication? StayOf(int studentId) =>
        db.RoomApplications.FirstOrDefault(a => a.StudentId == studentId && a.Status == AppStatus.CheckedIn);

    private bool HasOpenSwap(int studentId) =>
        db.RoomSwaps.Any(s => Open.Contains(s.Status) && (s.RequesterId == studentId || s.TargetStudentId == studentId));

    // ======================================================================
    // Student
    // ======================================================================

    // GET: Swap
    [Authorize(Roles = "Student")]
    public IActionResult Index()
    {
        LoadPage();
        return View(new SwapVM());
    }

    private void LoadPage()
    {
        var me = User.GetUserId();
        ViewBag.Me = me;
        ViewBag.Stay = StayOf(me);
        ViewBag.Swaps = db.RoomSwaps
            .Include(s => s.Requester)
            .Include(s => s.TargetStudent)
            .Where(s => s.RequesterId == me || s.TargetStudentId == me)
            .OrderByDescending(s => s.RequestedAt)
            .ToList();
    }

    // POST: Swap  (send a swap request)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Index(SwapVM vm)
    {
        var me = db.Students.Find(User.GetUserId())!;
        var myStay = StayOf(me.Id);

        if (myStay == null)
        {
            TempData["Info"] = "You can only swap rooms while you're checked in.";
            return RedirectToAction(nameof(Index));
        }
        if (HasOpenSwap(me.Id))
        {
            TempData["Info"] = "You already have a swap request in progress.";
            return RedirectToAction(nameof(Index));
        }

        Student? other = null;
        RoomApplication? otherStay = null;
        if (ModelState.IsValid)
        {
            var no = vm.StudentNo!.Trim().ToUpper();
            other = db.Students.FirstOrDefault(s => s.StudentNo == no && s.IsActive);
            otherStay = other == null ? null : StayOf(other.Id);

            if (other == null || otherStay == null)
            {
                ModelState.AddModelError("StudentNo", "No checked-in resident has that student ID.");
            }
            else if (other.Id == me.Id)
            {
                ModelState.AddModelError("StudentNo", "That's your own student ID.");
            }
            else if (otherStay.RoomId == myStay.RoomId)
            {
                ModelState.AddModelError("StudentNo", "You're already in the same room.");
            }
            else if (other.Gender != me.Gender)
            {
                ModelState.AddModelError("StudentNo", "You can only swap with a student in a block for your gender.");
            }
            else if (HasOpenSwap(other.Id))
            {
                ModelState.AddModelError("StudentNo", "That student already has a swap request in progress.");
            }
        }

        if (!ModelState.IsValid)
        {
            LoadPage();
            return View(vm);
        }

        db.RoomSwaps.Add(new RoomSwap
        {
            RequesterId = me.Id,
            TargetStudentId = other!.Id,
            RequesterRoomId = myStay.RoomId,
            TargetRoomId = otherStay!.RoomId,
            Status = "Pending",
            RequestedAt = DateTime.Now,
        });
        db.SaveChanges();

        TempData["Info"] = $"Swap request sent to {other.Name} (Room {otherStay.RoomId}). They need to accept it first.";
        return RedirectToAction(nameof(Index));
    }

    // POST: Swap/Respond/5?accept=true   (the other student accepts or declines)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Respond(int id, bool accept)
    {
        var s = db.RoomSwaps.FirstOrDefault(s => s.Id == id && s.TargetStudentId == User.GetUserId());
        if (s == null || s.Status != "Pending")
        {
            TempData["Info"] = "This swap request is no longer waiting for you.";
        }
        else
        {
            s.Status = accept ? "Accepted" : "Declined";
            db.SaveChanges();
            TempData["Info"] = accept
                ? "You accepted the swap. The hostel office will review it."
                : "You declined the swap request.";
        }

        return RedirectToAction(nameof(Index));
    }

    // POST: Swap/Cancel/5   (the student who asked changes their mind)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public IActionResult Cancel(int id)
    {
        var s = db.RoomSwaps.FirstOrDefault(s => s.Id == id && s.RequesterId == User.GetUserId());
        if (s == null || !Open.Contains(s.Status))
        {
            TempData["Info"] = "This swap request can't be cancelled any more.";
        }
        else
        {
            s.Status = "Cancelled";
            db.SaveChanges();
            TempData["Info"] = "Swap request cancelled.";
        }

        return RedirectToAction(nameof(Index));
    }

    // ======================================================================
    // Admin
    // ======================================================================

    // GET: Swap/Manage?status=Accepted
    [Authorize(Roles = "Admin")]
    public IActionResult Manage(string? status = "Accepted")
    {
        var q = db.RoomSwaps
            .Include(s => s.Requester)
            .Include(s => s.TargetStudent)
            .AsQueryable();

        // "All" = no status filter (an empty value would fall back to the default)
        if (!string.IsNullOrEmpty(status) && status != "All") q = q.Where(s => s.Status == status);

        ViewBag.Status = status ?? "";
        return View(q.OrderByDescending(s => s.RequestedAt).ToList());
    }

    // POST: Swap/Approve/5   -> the two students change rooms
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult Approve(int id)
    {
        var s = db.RoomSwaps.Find(id);
        if (s == null || s.Status != "Accepted")
        {
            TempData["Info"] = "Only swaps accepted by both students can be approved.";
            return RedirectToAction(nameof(Manage));
        }

        // Both must still be checked in, in the same rooms as when they asked
        var a = StayOf(s.RequesterId);
        var b = StayOf(s.TargetStudentId);
        if (a == null || b == null || a.RoomId != s.RequesterRoomId || b.RoomId != s.TargetRoomId)
        {
            TempData["Info"] = "Can't approve: one of the students has checked out or moved since the request.";
            return RedirectToAction(nameof(Manage));
        }

        // Swap the rooms on their contracts; one SaveChanges() saves all three changes together
        (a.RoomId, b.RoomId) = (b.RoomId, a.RoomId);
        s.Status = "Approved";
        db.SaveChanges();

        TempData["Info"] = $"Swap approved: Room {s.RequesterRoomId} and Room {s.TargetRoomId} have changed residents.";
        return RedirectToAction(nameof(Manage));
    }

    // POST: Swap/Reject
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public IActionResult Reject(RejectVM vm)
    {
        var s = db.RoomSwaps.Find(vm.Id);
        if (s == null || s.Status != "Accepted")
        {
            TempData["Info"] = "Only swaps waiting for approval can be rejected.";
        }
        else if (!ModelState.IsValid)
        {
            TempData["Info"] = "Enter a reason (up to 200 characters) to reject a swap.";
        }
        else
        {
            s.Status = "Rejected";
            s.RejectReason = vm.Reason!.Trim();
            db.SaveChanges();
            TempData["Info"] = "Swap rejected.";
        }

        return RedirectToAction(nameof(Manage));
    }
}
