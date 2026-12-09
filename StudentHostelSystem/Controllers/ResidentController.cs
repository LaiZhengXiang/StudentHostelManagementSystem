using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Admin: who lives where right now, by block, unit and room (PIC: Lai Zheng Xiang)
[Authorize(Roles = "Admin")]
public class ResidentController(DB db) : Controller
{
    // GET: Resident?blockId=A&unitId=A-03-01&search=ali&page=1
    public IActionResult Index(string? blockId, string? unitId, string? search, int page = 1)
    {
        // Residents = checked in, or checked in and waiting to check out
        var q = db.RoomApplications
            .Include(a => a.Student)
            .Include(a => a.Room)
            .Where(a => a.Status == AppStatus.CheckedIn || a.Status == AppStatus.CheckOutRequested);

        if (!string.IsNullOrEmpty(blockId)) q = q.Where(a => a.RoomId.StartsWith(blockId + "-"));
        if (!string.IsNullOrEmpty(unitId)) q = q.Where(a => a.Room.UnitId == unitId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(a => a.Student.Name.Contains(s) || a.Student.StudentNo.Contains(s) || a.RoomId.Contains(s));
        }

        q = q.OrderBy(a => a.RoomId).ThenBy(a => a.Student.Name);

        if (page < 1) page = 1;
        var model = q.ToPagedList(page, 15);
        if (page > model.PageCount && model.PageCount > 0) model = q.ToPagedList(model.PageCount, 15);

        ViewBag.BlockId = blockId ?? "";
        ViewBag.UnitId = unitId ?? "";
        ViewBag.Search = search ?? "";

        if (Request.IsAjax()) return PartialView("_ResidentTable", model);

        ViewBag.Blocks = db.Blocks.OrderBy(b => b.Id).ToList();
        ViewBag.Units = UnitIds(blockId);
        ViewBag.Total = db.RoomApplications.Count(a => a.Status == AppStatus.CheckedIn || a.Status == AppStatus.CheckOutRequested);
        return View(model);
    }

    // GET: Resident/Units?blockId=A  -> ["A-01-01", "A-03-01"]  (fills the Unit dropdown by AJAX)
    public IActionResult Units(string? blockId) => Json(UnitIds(blockId));

    private List<string> UnitIds(string? blockId) =>
        string.IsNullOrEmpty(blockId)
            ? []
            : db.Units.Where(u => u.BlockId == blockId).OrderBy(u => u.Id).Select(u => u.Id).ToList();
}
