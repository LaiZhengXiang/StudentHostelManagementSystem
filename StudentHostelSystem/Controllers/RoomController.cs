using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Room Maintenance (PIC: Lai Zheng Xiang)
// Only admins can manage rooms.
[Authorize(Roles = "Admin")]
public class RoomController(DB db, Helper hp) : Controller
{
    // Room photos are saved in wwwroot/rooms/ at 800x600
    private const string PhotoFolder = "rooms";

    // Builds the room ID: ("A-03-01", "a") -> "A-03-01-A"
    private static string MakeId(string unitId, string roomNo) =>
        $"{unitId}-{roomNo.Trim().ToUpper()}";

    // Fills the Unit dropdown, grouped by block
    private void LoadUnits()
    {
        var groups = new Dictionary<string, SelectListGroup>();
        ViewBag.Units = db.Units
            .Include(u => u.Block)
            .OrderBy(u => u.Id)
            .ToList()
            .Select(u =>
            {
                if (!groups.TryGetValue(u.BlockId, out var g))
                {
                    g = groups[u.BlockId] = new SelectListGroup { Name = u.Block.Name };
                }
                return new SelectListItem($"{u.Id} (floor {u.Floor})", u.Id) { Group = g };
            })
            .ToList();
    }

    // GET: Room/Index?blockId=A&unitId=A-03-01&size=Double&status=Available&sort=rent&page=1
    public IActionResult Index(string? blockId, string? unitId, string? size, string? status, string? search, string? sort, int pageSize = 10, int page = 1)
    {
        if (pageSize is not (10 or 20 or 50)) pageSize = 10;

        ViewBag.BlockId = blockId ?? "";
        ViewBag.UnitId = unitId ?? "";
        ViewBag.Size = size ?? "";
        ViewBag.Status = status ?? "";
        ViewBag.Search = search ?? "";
        ViewBag.PageSize = pageSize;
        if (sort is not ("rent" or "rent_desc" or "free")) sort = "";   // "" = by room ID
        ViewBag.Sort = sort;

        var q = db.Rooms.Include(r => r.Unit).ThenInclude(u => u.Block).AsQueryable();

        if (!string.IsNullOrEmpty(blockId)) q = q.Where(r => r.Unit.BlockId == blockId);
        if (!string.IsNullOrEmpty(unitId)) q = q.Where(r => r.UnitId == unitId);
        if (size is "Single" or "Double") q = q.Where(r => r.Size == size);
        if (status is "Available" or "Maintenance") q = q.Where(r => r.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Room ID already holds block, floor, unit and room: "A-01-01-A"
            var s = search.Trim();
            q = q.Where(r => r.Id.Contains(s) || r.Unit.Block.Name.Contains(s));
        }

        // Sorting. By room ID (default) keeps rooms of the same unit together, so the table can group them.
        var sorted = sort switch
        {
            "rent" => q.OrderBy(r => r.Rent).ThenBy(r => r.Id),
            "rent_desc" => q.OrderByDescending(r => r.Rent).ThenBy(r => r.Id),
            // Most free beds first: beds (1 or 2) minus beds taken
            "free" => q.OrderByDescending(r => (r.Size == "Double" ? 2 : 1) - r.Applications.Count(a => AppStatus.TakesBed.Contains(a.Status))).ThenBy(r => r.Id),
            _ => q.OrderBy(r => r.Id),
        };

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, pageSize);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, pageSize);
        }

        // For the rooms on this page: beds in use, and how many applications each has (any status)
        var ids = model.Select(r => r.Id).ToList();
        var apps = db.RoomApplications
            .Where(a => ids.Contains(a.RoomId))
            .GroupBy(a => a.RoomId)
            .Select(g => new { g.Key, All = g.Count(), Taken = g.Count(a => AppStatus.TakesBed.Contains(a.Status)) })
            .ToList();
        ViewBag.AppCount = apps.ToDictionary(x => x.Key, x => x.All);
        ViewBag.BedsTaken = apps.ToDictionary(x => x.Key, x => x.Taken);

        // What's inside each block / unit (floors, rooms single/double, beds), for the unit headings
        var (blockStats, unitStats) = RoomStats.Load(db);
        ViewBag.UnitStats = unitStats;

        // Clicked into a unit (or a block)? Show its summary card on top
        var scopeUnit = db.Units.Include(u => u.Block).FirstOrDefault(u => u.Id == unitId);
        var scopeBlock = db.Blocks.FirstOrDefault(b => b.Id == blockId);
        if (scopeUnit != null)
            ViewBag.Scope = new ScopeVM(scopeUnit.Block, scopeUnit, null, unitStats.GetValueOrDefault(scopeUnit.Id) ?? new(), Url.Action("Index")!);
        else if (scopeBlock != null)
            ViewBag.Scope = new ScopeVM(scopeBlock, null, null, blockStats.GetValueOrDefault(scopeBlock.Id) ?? new(), Url.Action("Index")!);

        // AJAX filter (live-filter.js): send only the table
        if (Request.IsAjax()) return PartialView("_RoomTable", model);

        ViewBag.Blocks = db.Blocks.OrderBy(b => b.Id).ToList();

        // Units of each block, e.g. { "A": ["A-01-01", "A-03-01"] }, for the Unit dropdown
        ViewBag.UnitsByBlock = db.Units
            .OrderBy(u => u.Id)
            .Select(u => new { u.BlockId, u.Id })
            .ToList()
            .GroupBy(x => x.BlockId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        return View(model);
    }

    // After add / edit / delete: go back to the page the admin came from (Hostel Layout tree or All Rooms).
    // No returnUrl (or one pointing to another site) -> the tree, opened at this room / unit.
    private IActionResult Back(string? returnUrl, string open) =>
        Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction("Index", "Block", new { open });

    // GET: Room/CheckRoom?unitId=A-03-01&roomNo=A   (called by [Remote] while typing)
    public IActionResult CheckRoom(string? unitId, string? roomNo)
    {
        if (string.IsNullOrEmpty(unitId) || string.IsNullOrEmpty(roomNo))
        {
            return Json(true);   // not filled in yet, nothing to check
        }

        var id = MakeId(unitId, roomNo);
        return Json(!db.Rooms.Any(r => r.Id == id));
    }

    // Photo checks shared by Create and Edit
    private void ValidatePhoto(RoomVM vm)
    {
        if (vm.Photo != null)
        {
            var err = hp.ValidatePhoto(vm.Photo);   // JPG/PNG only, max 1MB
            if (err != "") ModelState.AddModelError(nameof(RoomVM.Photo), err);
        }
    }

    // GET: Room/Create?unitId=A-03-01
    public IActionResult Create(string? unitId)
    {
        LoadUnits();
        return View(new RoomVM { UnitId = unitId ?? "" });
    }

    // POST: Room/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(RoomVM vm, string? returnUrl)
    {
        var id = MakeId(vm.UnitId, vm.RoomNo ?? "");

        // [Remote] only runs in the browser, so check again on the server
        if (ModelState.IsValid(nameof(RoomVM.UnitId)) && !db.Units.Any(u => u.Id == vm.UnitId))
        {
            ModelState.AddModelError(nameof(RoomVM.UnitId), "Please choose a unit.");
        }
        if (ModelState.IsValid(nameof(RoomVM.RoomNo)) && db.Rooms.Any(r => r.Id == id))
        {
            ModelState.AddModelError(nameof(RoomVM.RoomNo), "This room already exists.");
        }
        ValidatePhoto(vm);

        if (ModelState.IsValid)
        {
            db.Rooms.Add(new Room
            {
                Id = id,
                UnitId = vm.UnitId,
                RoomNo = vm.RoomNo!.Trim().ToUpper(),   // only runs when valid, so not null here
                Size = vm.Size,
                Rent = vm.Rent!.Value,
                Status = vm.Status,
                PhotoURL = vm.Photo != null ? hp.SavePhoto(vm.Photo, PhotoFolder, 800, 600) : "",
            });
            db.SaveChanges();

            TempData["Info"] = $"Room {id} created.";
            return Back(returnUrl, id);
        }

        LoadUnits();
        return View(vm);
    }

    // GET: Room/Edit/A-03-01-A
    public IActionResult Edit(string id)
    {
        var r = db.Rooms.Find(id);
        if (r == null)
        {
            TempData["Info"] = "Room not found.";
            return RedirectToAction(nameof(Index));
        }

        ViewBag.Students = db.RoomApplications.Count(a => a.RoomId == r.Id && AppStatus.Active.Contains(a.Status));
        return View(new RoomVM
        {
            UnitId = r.UnitId,
            RoomNo = r.RoomNo,
            Size = r.Size,
            Rent = r.Rent,
            Status = r.Status,
            PhotoURL = r.PhotoURL,
        });
    }

    // POST: Room/Edit/A-03-01-A
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(string id, RoomVM vm, string? returnUrl)
    {
        var r = db.Rooms.Find(id);
        if (r == null)
        {
            TempData["Info"] = "Room not found.";
            return RedirectToAction(nameof(Index));
        }

        ValidatePhoto(vm);

        // While a student lives in (or has applied for) this room, only the photo may change:
        // a new size, rent or Maintenance status would break what they signed up for.
        var students = db.RoomApplications.Count(a => a.RoomId == r.Id && AppStatus.Active.Contains(a.Status));
        if (students > 0)
        {
            var why = $"{students} student(s) live in or have applied for this room. Check them out (or reject the application) first.";
            if (vm.Size != r.Size) ModelState.AddModelError(nameof(RoomVM.Size), $"Can't change the size: {why}");
            if (vm.Rent != null && vm.Rent != r.Rent) ModelState.AddModelError(nameof(RoomVM.Rent), $"Can't change the rent: {why}");
            if (vm.Status != r.Status) ModelState.AddModelError(nameof(RoomVM.Status), $"Can't change the status: {why}");
        }
        ViewBag.Students = students;

        // The ID (unit + room letter) can't change, so only these fields are saved
        if (ModelState.IsValid)
        {
            r.Size = vm.Size;
            r.Rent = vm.Rent!.Value;
            r.Status = vm.Status;

            if (vm.Photo != null)
            {
                hp.DeletePhoto(r.PhotoURL, PhotoFolder);   // remove the old file
                r.PhotoURL = hp.SavePhoto(vm.Photo, PhotoFolder, 800, 600);
            }
            db.SaveChanges();

            TempData["Info"] = $"Room {r.Id} updated.";
            return Back(returnUrl, r.Id);
        }

        vm.PhotoURL = r.PhotoURL;
        return View(vm);
    }

    // POST: Room/Delete/A-03-01-A
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(string id, string? returnUrl)
    {
        var r = db.Rooms.Include(r => r.Applications).FirstOrDefault(r => r.Id == id);
        if (r == null)
        {
            TempData["Info"] = "Room not found.";
            return RedirectToAction(nameof(Index));
        }

        // Same rule as [DeleteBehavior(Restrict)] on RoomApplication.Room, with a friendly message
        if (r.Applications.Count > 0)
        {
            TempData["Info"] = $"Can't delete Room {r.Id}: it has {r.Applications.Count} application(s). Set it to Maintenance instead.";
            return Back(returnUrl, r.UnitId);
        }

        hp.DeletePhoto(r.PhotoURL, PhotoFolder);
        db.Rooms.Remove(r);
        db.SaveChanges();

        TempData["Info"] = $"Room {r.Id} deleted.";
        return Back(returnUrl, r.UnitId);
    }
}
