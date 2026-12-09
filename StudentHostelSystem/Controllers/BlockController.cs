using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Controllers;

// Block Maintenance (PIC: Lai Zheng Xiang)
// Only admins can manage blocks.
[Authorize(Roles = "Admin")]
public class BlockController(DB db) : Controller
{
    // GET: Block/Index?gender=M
    public IActionResult Index(string? gender)
    {
        ViewBag.Gender = gender ?? "";

        // Include units and their rooms so the list can show how many each block has
        var q = db.Blocks
            .Include(b => b.Units)
            .ThenInclude(u => u.Rooms)
            .AsQueryable();

        if (gender is "M" or "F")
        {
            q = q.Where(b => b.Gender == gender);
        }

        var model = q.OrderBy(b => b.Id).ToList();

        // AJAX filter (live-filter.js): send only the table
        if (Request.IsAjax()) return PartialView("_BlockTable", model);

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
            return RedirectToAction(nameof(Index));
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

        // The ID can't change (units and rooms use it), so only Name and Gender are saved
        if (ModelState.IsValid)
        {
            b.Name = vm.Name.Trim();
            b.Gender = vm.Gender;
            db.SaveChanges();

            TempData["Info"] = $"Block {b.Id} updated.";
            return RedirectToAction(nameof(Index));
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
