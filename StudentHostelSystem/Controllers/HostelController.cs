using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Student side of the hostel: browse rooms, room detail (PIC: Lai Zheng Xiang)
[Authorize(Roles = "Student")]
public class HostelController(DB db) : Controller
{
    // Rooms this student may see: Available rooms in blocks for their gender,
    // with the number of beds already taken worked out by the database.
    // Static so ApplicationController can use the same rule.
    public static IQueryable<RoomCardVM> RoomsFor(DB db, string gender) =>
        db.Rooms
            .Where(r => r.Status == "Available" && r.Unit.Block.Gender == gender)
            .Select(r => new RoomCardVM
            {
                Id = r.Id,
                BlockName = r.Unit.Block.Name,
                Floor = r.Unit.Floor,
                UnitId = r.UnitId,
                Size = r.Size,
                Rent = r.Rent,
                PhotoURL = r.PhotoURL,
                Capacity = r.Size == "Double" ? 2 : 1,
                Taken = r.Applications.Count(a => AppStatus.Active.Contains(a.Status)),   // pending applications hold the bed too
            });

    // GET: Hostel/Rooms?blockId=A&size=Double&maxRent=400&freeOnly=true&sort=rent&page=1
    // Called normally (whole page) and by AJAX when a filter changes (only the cards).
    public IActionResult Rooms(string? blockId, string? size, decimal? maxRent, bool freeOnly = true, string? sort = "rent", int page = 1)
    {
        var student = db.Students.Find(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        var q = RoomsFor(db, student.Gender);

        // Highest rent, so the slider's right end shows every room
        var highest = q.Select(r => (decimal?)r.Rent).Max() ?? 0;
        var topRent = Math.Max(100, (int)Math.Ceiling(highest / 50) * 50);   // round up to the next RM 50

        if (!string.IsNullOrEmpty(blockId)) q = q.Where(r => r.Id.StartsWith(blockId + "-"));
        if (size is "Single" or "Double") q = q.Where(r => r.Size == size);
        if (maxRent != null) q = q.Where(r => r.Rent <= maxRent);
        if (freeOnly) q = q.Where(r => r.Taken < r.Capacity);

        q = sort switch
        {
            "rent_desc" => q.OrderByDescending(r => r.Rent).ThenBy(r => r.Id),
            "room" => q.OrderBy(r => r.Id),
            _ => q.OrderBy(r => r.Rent).ThenBy(r => r.Id),
        };

        if (page < 1) page = 1;
        var model = q.ToPagedList(page, 9);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = q.ToPagedList(model.PageCount, 9);
        }

        ViewBag.BlockId = blockId ?? "";
        ViewBag.Size = size ?? "";
        ViewBag.MaxRent = maxRent ?? topRent;
        ViewBag.TopRent = topRent;
        ViewBag.FreeOnly = freeOnly;
        ViewBag.Sort = sort ?? "rent";

        if (Request.IsAjax())
        {
            return PartialView("_RoomCards", model);   // AJAX: only the cards, no page reload
        }

        ViewBag.Gender = student.Gender;
        ViewBag.Blocks = db.Blocks.Where(b => b.Gender == student.Gender).OrderBy(b => b.Id).ToList();
        return View(model);
    }

    // GET: Hostel/RoomDetail/A-03-01-A
    public IActionResult RoomDetail(string id)
    {
        var student = db.Students.Find(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        var room = RoomsFor(db, student.Gender).FirstOrDefault(r => r.Id == id);
        if (room == null)
        {
            TempData["Info"] = "That room isn't available.";
            return RedirectToAction(nameof(Rooms));
        }

        // So the page can say why the Apply button is off
        ViewBag.ActiveRoomId = db.RoomApplications
            .Where(a => a.StudentId == student.Id && AppStatus.Active.Contains(a.Status))
            .Select(a => a.RoomId)
            .FirstOrDefault();

        return View(room);
    }

    // ======================================================================
    // Interactive floor plan with live availability
    // ======================================================================

    // GET: Hostel/FloorPlan
    public IActionResult FloorPlan()
    {
        var student = db.Students.Find(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        var blocks = db.Blocks.Where(b => b.Gender == student.Gender).OrderBy(b => b.Id).ToList();

        // Floors of each block, e.g. { "A": [1, 3], "B": [1] }, so the Floor dropdown can change without asking the server
        ViewBag.Floors = db.Units
            .Where(u => u.Block.Gender == student.Gender)
            .Select(u => new { u.BlockId, u.Floor })
            .Distinct()
            .ToList()
            .GroupBy(x => x.BlockId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Floor).OrderBy(f => f).ToList());

        ViewBag.ActiveRoomId = db.RoomApplications
            .Where(a => a.StudentId == student.Id && AppStatus.Active.Contains(a.Status))
            .Select(a => a.RoomId)
            .FirstOrDefault();

        return View(blocks);
    }

    // GET: Hostel/FloorPlanData?blockId=A&floor=3
    // Called by AJAX when the floor changes and again every 10 seconds, so the colours stay live.
    public IActionResult FloorPlanData(string blockId, int floor)
    {
        var student = db.Students.Find(User.GetUserId());
        if (student == null) return Unauthorized();

        var units = db.Units
            .Where(u => u.BlockId == blockId && u.Floor == floor && u.Block.Gender == student.Gender)
            .OrderBy(u => u.Id)
            .Select(u => new FloorUnitVM
            {
                UnitId = u.Id,
                Rooms = u.Rooms.OrderBy(r => r.RoomNo).Select(r => new RoomCardVM
                {
                    Id = r.Id,
                    BlockName = u.Block.Name,
                    Floor = u.Floor,
                    UnitId = u.Id,
                    Size = r.Size,
                    Rent = r.Rent,
                    PhotoURL = r.PhotoURL,
                    Status = r.Status,
                    Capacity = r.Size == "Double" ? 2 : 1,
                    Taken = r.Applications.Count(a => AppStatus.Active.Contains(a.Status)),   // pending applications hold the bed too
                }).ToList(),
            })
            .ToList();

        return PartialView("_FloorPlan", units);
    }
}
