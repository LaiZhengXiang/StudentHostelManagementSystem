using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Unit Maintenance (PIC: Lai Zheng Xiang)
// Only admins can manage units.
[Authorize(Roles = "Admin")]
public class UnitController(DB db) : Controller
{
    // Builds the unit ID: ("A", 3, 1) -> "A-03-01"
    private static string MakeId(string blockId, int floor, int unitNo) =>
        $"{blockId}-{floor:00}-{unitNo:00}";

    // Fills the Block dropdown, e.g. "A - Block A (Male)"
    private void LoadBlocks()
    {
        ViewBag.Blocks = db.Blocks
            .OrderBy(b => b.Id)
            .ToList()
            .Select(b => new SelectListItem(
                $"{b.Id} - {b.Name} ({(b.Gender == "M" ? "Male" : "Female")})", b.Id))
            .ToList();
    }

    // GET: Unit/Index?blockId=A&floor=3&page=1
    public IActionResult Index(string? blockId, int? floor, int page = 1)
    {
        ViewBag.BlockId = blockId ?? "";
        ViewBag.Floor = floor;
        LoadBlocks();

        var q = db.Units.Include(u => u.Block).Include(u => u.Rooms).AsQueryable();

        if (!string.IsNullOrEmpty(blockId)) q = q.Where(u => u.BlockId == blockId);
        if (floor != null) q = q.Where(u => u.Floor == floor);

        // IDs are zero-padded ("A-03-01"), so sorting by ID sorts by block, floor, unit
        var sorted = q.OrderBy(u => u.Id);

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, 15);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, 15);
        }

        // For the breadcrumb: "Blocks > Block A > Floor 3"
        ViewBag.BlockName = db.Blocks.Where(b => b.Id == blockId).Select(b => b.Name).FirstOrDefault();

        // AJAX filter (live-filter.js): send only the table
        if (Request.IsAjax()) return PartialView("_UnitTable", model);

        // Floors that exist in each block, e.g. { "A": [1, 3], "B": [1] }, for the Floor dropdown
        ViewBag.FloorsByBlock = db.Units
            .Select(u => new { u.BlockId, u.Floor })
            .Distinct()
            .ToList()
            .GroupBy(x => x.BlockId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Floor).OrderBy(f => f).ToList());

        return View(model);
    }

    // GET: Unit/CheckUnit?blockId=A&floor=3&unitNo=1&oldId=   (called by [Remote] while typing)
    public IActionResult CheckUnit(string? blockId, int? floor, int? unitNo, string? oldId)
    {
        if (string.IsNullOrEmpty(blockId) || floor == null || unitNo == null)
        {
            return Json(true);   // not filled in yet, nothing to check
        }

        var id = MakeId(blockId, floor.Value, unitNo.Value);
        return Json(id == oldId || !db.Units.Any(u => u.Id == id));
    }

    // Server-side checks shared by Create and Edit
    private void Validate(UnitVM vm, string newId)
    {
        if (ModelState.IsValid(nameof(UnitVM.BlockId)) && !db.Blocks.Any(b => b.Id == vm.BlockId))
        {
            ModelState.AddModelError(nameof(UnitVM.BlockId), "Please choose a block.");
        }

        if (ModelState.IsValid && newId != vm.OldId && db.Units.Any(u => u.Id == newId))
        {
            ModelState.AddModelError(nameof(UnitVM.UnitNo), "This unit already exists.");
        }
    }

    // GET: Unit/Create?blockId=A
    public IActionResult Create(string? blockId)
    {
        LoadBlocks();
        return View(new UnitVM { BlockId = blockId ?? "" });
    }

    // POST: Unit/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(UnitVM vm)
    {
        var id = MakeId(vm.BlockId, vm.Floor ?? 0, vm.UnitNo ?? 0);
        vm.OldId = null;
        Validate(vm, id);

        if (ModelState.IsValid)
        {
            db.Units.Add(new Unit
            {
                Id = id,
                BlockId = vm.BlockId,
                Floor = vm.Floor!.Value,
                UnitNo = vm.UnitNo!.Value.ToString("00"),   // 1 -> "01"
            });
            db.SaveChanges();

            TempData["Info"] = $"Unit {id} created.";
            return RedirectToAction(nameof(Index), new { blockId = vm.BlockId });
        }

        LoadBlocks();
        return View(vm);
    }

    // GET: Unit/Edit/A-03-01
    public IActionResult Edit(string id)
    {
        var u = db.Units.Include(u => u.Rooms).FirstOrDefault(u => u.Id == id);
        if (u == null)
        {
            TempData["Info"] = "Unit not found.";
            return RedirectToAction(nameof(Index));
        }
        if (u.Rooms.Count > 0)
        {
            TempData["Info"] = $"Can't edit Unit {u.Id}: it has {u.Rooms.Count} room(s) whose IDs depend on it.";
            return RedirectToAction(nameof(Index), new { blockId = u.BlockId });
        }

        LoadBlocks();
        return View(new UnitVM
        {
            OldId = u.Id,
            BlockId = u.BlockId,
            Floor = u.Floor,
            UnitNo = int.Parse(u.UnitNo),   // "01" -> 1
        });
    }

    // POST: Unit/Edit
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(UnitVM vm)
    {
        var u = db.Units.Include(u => u.Rooms).FirstOrDefault(u => u.Id == vm.OldId);
        if (u == null)
        {
            TempData["Info"] = "Unit not found.";
            return RedirectToAction(nameof(Index));
        }
        if (u.Rooms.Count > 0)
        {
            TempData["Info"] = $"Can't edit Unit {u.Id}: it has {u.Rooms.Count} room(s) whose IDs depend on it.";
            return RedirectToAction(nameof(Index), new { blockId = u.BlockId });
        }

        var newId = MakeId(vm.BlockId, vm.Floor ?? 0, vm.UnitNo ?? 0);
        Validate(vm, newId);

        if (ModelState.IsValid && newId == u.Id)
        {
            TempData["Info"] = "No changes made.";
            return RedirectToAction(nameof(Index), new { blockId = u.BlockId });
        }

        if (ModelState.IsValid)
        {
            // The ID is the primary key, and EF can't change a key.
            // The unit has no rooms, so it is safe to delete the old row and add a new one.
            db.Units.Remove(u);
            db.Units.Add(new Unit
            {
                Id = newId,
                BlockId = vm.BlockId,
                Floor = vm.Floor!.Value,
                UnitNo = vm.UnitNo!.Value.ToString("00"),
            });
            db.SaveChanges();

            TempData["Info"] = $"Unit {u.Id} changed to {newId}.";
            return RedirectToAction(nameof(Index), new { blockId = vm.BlockId });
        }

        LoadBlocks();
        return View(vm);
    }

    // POST: Unit/Delete/A-03-01
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(string id)
    {
        var u = db.Units.Include(u => u.Rooms).FirstOrDefault(u => u.Id == id);
        if (u == null)
        {
            TempData["Info"] = "Unit not found.";
            return RedirectToAction(nameof(Index));
        }

        if (u.Rooms.Count > 0)
        {
            // Same rule as [DeleteBehavior(Restrict)] in DB.cs, but with a friendly message
            TempData["Info"] = $"Can't delete Unit {u.Id}: it still has {u.Rooms.Count} room(s). Delete its rooms first.";
        }
        else
        {
            db.Units.Remove(u);
            db.SaveChanges();
            TempData["Info"] = $"Unit {u.Id} deleted.";
        }

        return RedirectToAction(nameof(Index), new { blockId = u.BlockId });
    }
}
