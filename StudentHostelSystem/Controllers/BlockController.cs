using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Controllers;

// Block Maintenance (PIC: Lai Zheng Xiang)
// Only admins can manage blocks.
[Authorize(Roles = "Admin")]
public class BlockController(DB db) : Controller
{
    // GET: Block?open=A-01-01   -> Hostel Layout: Block > Floor > Unit > Room in one tree
    // "open" (optional) is the block / floor / unit / room to open and highlight; hostel-tree.js reads it.
    public IActionResult Index()
    {
        // Every block with its units and rooms (a hostel has tens to hundreds of rooms, fine to load at once)
        var model = db.Blocks
            .Include(b => b.Units).ThenInclude(u => u.Rooms)
            .OrderBy(b => b.Id)
            .ToList();

        // Floors, units, rooms (single/double) and beds of every block and unit, for the summary chips
        var (blockStats, unitStats) = RoomStats.Load(db);
        ViewBag.BlockStats = blockStats;
        ViewBag.UnitStats = unitStats;

        // Per room: beds in use, and how many applications it has (a room with applications can't be deleted)
        var apps = db.RoomApplications
            .GroupBy(a => a.RoomId)
            .Select(g => new { g.Key, All = g.Count(), Taken = g.Count(a => AppStatus.TakesBed.Contains(a.Status)) })
            .ToList();
        ViewBag.AppCount = apps.ToDictionary(x => x.Key, x => x.All);
        ViewBag.BedsTaken = apps.ToDictionary(x => x.Key, x => x.Taken);

        return View(model);
    }

    // GET: Block/CheckId?id=A   (called by [Remote] while the admin types)
    public IActionResult CheckId(string id)
    {
        id = (id ?? "").Trim().ToUpper();
        return Json(!db.Blocks.Any(b => b.Id == id));
    }

    // GET: Block/Create
    public IActionResult Create()
    {
        return View(new BlockVM());
    }

    // POST: Block/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(BlockVM vm)
    {
        var id = (vm.Id ?? "").Trim().ToUpper();   // "a" -> "A" (an empty box arrives as null)

        // [Remote] only runs in the browser, so check again on the server
        if (ModelState.IsValid(nameof(BlockVM.Id)) && db.Blocks.Any(b => b.Id == id))
        {
            ModelState.AddModelError(nameof(BlockVM.Id), "This Block ID already exists.");
        }

        if (ModelState.IsValid)
        {
            db.Blocks.Add(new Block
            {
                Id = id,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
            });
            db.SaveChanges();

            TempData["Info"] = $"Block {id} created.";
            return RedirectToAction(nameof(Index), new { open = id });
        }

        return View(vm);
    }

    // GET: Block/Edit/A
    public IActionResult Edit(string id)
    {
        var b = db.Blocks.Find(id);
        if (b == null)
        {
            TempData["Info"] = "Block not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(new BlockVM
        {
            Id = b.Id,
            Name = b.Name,
            Gender = b.Gender,
        });
    }

    // POST: Block/Edit/A
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(BlockVM vm)
    {
        var b = db.Blocks.Find(vm.Id);
        if (b == null)
        {
            TempData["Info"] = "Block not found.";
            return RedirectToAction(nameof(Index));
        }

        // Changing Male <-> Female while students live in (or applied for) this block would put them in the wrong block
        if (ModelState.IsValid(nameof(BlockVM.Gender)) && vm.Gender != b.Gender)
        {
            var students = db.RoomApplications.Count(a => a.Room.Unit.BlockId == b.Id && AppStatus.Active.Contains(a.Status));
            if (students > 0)
            {
                ModelState.AddModelError(nameof(BlockVM.Gender),
                    $"Can't change Male/Female: {students} student(s) live in or have applied for rooms in this block.");
            }
        }

        // The ID can't change (units and rooms use it), so only Name and Gender are saved
        if (ModelState.IsValid)
        {
            b.Name = vm.Name.Trim();
            b.Gender = vm.Gender;
            db.SaveChanges();

            TempData["Info"] = $"Block {b.Id} updated.";
            return RedirectToAction(nameof(Index), new { open = b.Id });
        }

        return View(vm);
    }

    // POST: Block/Delete/A
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(string id)
    {
        var b = db.Blocks.Include(b => b.Units).FirstOrDefault(b => b.Id == id);
        if (b == null)
        {
            TempData["Info"] = "Block not found.";
        }
        else if (b.Units.Count > 0)
        {
            // Same rule as [DeleteBehavior(Restrict)] in DB.cs, but with a friendly message
            TempData["Info"] = $"Can't delete Block {b.Id}: it still has {b.Units.Count} unit(s). Delete its units first.";
        }
        else
        {
            db.Blocks.Remove(b);
            db.SaveChanges();
            TempData["Info"] = $"Block {b.Id} deleted.";
        }

        return RedirectToAction(nameof(Index));
    }
}
