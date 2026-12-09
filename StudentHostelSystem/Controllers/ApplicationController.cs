using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Controllers;

// Student: apply for a room, see my application, cancel it (PIC: Lai Zheng Xiang)
[Authorize(Roles = "Student")]
public class ApplicationController(DB db) : Controller
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    // Start date must be within the next 90 days
    private const int MaxDaysAhead = 90;

    // Contract end = start + 6 or 12 months, minus 1 day
    // e.g. 1 Jan 2027 + 12 months -> 31 Dec 2027
    public static DateOnly EndDate(DateOnly start, int months) => start.AddMonths(months).AddDays(-1);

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

        // Rule from the spec: the contract can't go past the graduation date
        if (ModelState.IsValid)
        {
            var end = EndDate(vm.StartDate!.Value, vm.Months!.Value);
            if (end > student.GraduationDate)
            {
                ModelState.AddModelError("Months",
                    $"This contract would end on {end:d MMM yyyy}, after your graduation date ({student.GraduationDate:d MMM yyyy}). Choose a shorter contract or an earlier start date.");
            }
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
            EndDate = EndDate(vm.StartDate.Value, vm.Months!.Value),
            AppliedAt = DateTime.Now,
            Status = AppStatus.Pending,
        });
        db.SaveChanges();

        TempData["Info"] = $"Application sent for Room {room.Id}. We'll let you know once the hostel office reviews it.";
        return RedirectToAction(nameof(Index));
    }

    // GET: Application  ("My Application")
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
}
