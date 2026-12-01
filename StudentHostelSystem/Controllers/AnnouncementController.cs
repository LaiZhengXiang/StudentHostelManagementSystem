using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

[Authorize]
public class AnnouncementController(DB db) : Controller
{
    public static readonly string[] Categories = ["General", "Maintenance", "Finance", "Event"];

    // GET: Announcement/Index (Admin & Student - active published announcements)
    public IActionResult Index(string? search, string? category, int page = 1)
    {
        search = search?.Trim() ?? "";
        category ??= "";

        ViewBag.Search = search;
        ViewBag.Category = category;

        var now = DateTime.Now;
        var q = db.Announcements
            .Include(a => a.CreatedBy)
            .Where(a => a.IsPublished && a.PublishedAt <= now && (a.ExpiresAt == null || a.ExpiresAt >= now));

        if (search != "")
        {
            q = q.Where(a => a.Title.Contains(search) || a.Content.Contains(search));
        }

        if (Categories.Contains(category))
        {
            q = q.Where(a => a.Category == category);
        }

        if (page < 1) page = 1;
        var model = q.OrderByDescending(a => a.PublishedAt).ToPagedList(page, 8);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = q.OrderByDescending(a => a.PublishedAt).ToPagedList(model.PageCount, 8);
        }

        return View(model);
    }

    // GET: Announcement/Detail/5
    public IActionResult Detail(int id)
    {
        var a = db.Announcements.Include(x => x.CreatedBy).FirstOrDefault(x => x.Id == id);
        var now = DateTime.Now;

        if (a == null || (!User.IsInRole("Admin") && (!a.IsPublished || a.PublishedAt > now || (a.ExpiresAt != null && a.ExpiresAt < now))))
        {
            TempData["Info"] = "Announcement not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(a);
    }

    // GET: Announcement/Manage (Admin)
    [Authorize(Roles = "Admin")]
    public IActionResult Manage(string? search, string? category, string? status, int page = 1)
    {
        search = search?.Trim() ?? "";
        category ??= "";
        status ??= "";

        ViewBag.Search = search;
        ViewBag.Category = category;
        ViewBag.Status = status;

        var now = DateTime.Now;
        var q = db.Announcements.Include(a => a.CreatedBy).AsQueryable();

        if (search != "")
        {
            q = q.Where(a => a.Title.Contains(search) || a.Content.Contains(search));
        }

        if (Categories.Contains(category))
        {
            q = q.Where(a => a.Category == category);
        }

        if (status == "Published")
        {
            q = q.Where(a => a.IsPublished && a.PublishedAt <= now && (a.ExpiresAt == null || a.ExpiresAt >= now));
        }
        else if (status == "Scheduled")
        {
            q = q.Where(a => a.IsPublished && a.PublishedAt > now);
        }
        else if (status == "Expired")
        {
            q = q.Where(a => a.ExpiresAt != null && a.ExpiresAt < now);
        }
        else if (status == "Draft")
        {
            q = q.Where(a => !a.IsPublished);
        }

        if (page < 1) page = 1;
        var model = q.OrderByDescending(a => a.PublishedAt).ToPagedList(page, 10);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = q.OrderByDescending(a => a.PublishedAt).ToPagedList(model.PageCount, 10);
        }

        return View(model);
    }

    // GET: Announcement/Create (Admin)
    [Authorize(Roles = "Admin")]
    public IActionResult Create()
    {
        return View(new AnnouncementVM
        {
            PublishedAt = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, DateTime.Now.Minute, 0),
        });
    }

    // POST: Announcement/Create (Admin)
    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(AnnouncementVM vm)
    {
        if (!Categories.Contains(vm.Category))
        {
            ModelState.AddModelError(nameof(AnnouncementVM.Category), "Invalid category.");
        }

        if (vm.ExpiresAt.HasValue && vm.ExpiresAt.Value <= vm.PublishedAt)
        {
            ModelState.AddModelError(nameof(AnnouncementVM.ExpiresAt), "Expiry date must be later than publish date.");
        }

        if (ModelState.IsValid)
        {
            db.Announcements.Add(new Announcement
            {
                Title = vm.Title.Trim(),
                Content = vm.Content.Trim(),
                Category = vm.Category,
                IsPublished = vm.IsPublished,
                PublishedAt = vm.PublishedAt,
                ExpiresAt = vm.ExpiresAt,
                CreatedByEmail = User.Identity?.Name,
            });
            db.SaveChanges();

            TempData["Info"] = $"Announcement '{vm.Title.Trim()}' created.";
            return RedirectToAction(nameof(Manage));
        }

        return View(vm);
    }

    // GET: Announcement/Edit/5 (Admin)
    [Authorize(Roles = "Admin")]
    public IActionResult Edit(int id)
    {
        var a = db.Announcements.Find(id);
        if (a == null)
        {
            TempData["Info"] = "Announcement not found.";
            return RedirectToAction(nameof(Manage));
        }

        return View(new AnnouncementVM
        {
            Id = a.Id,
            Title = a.Title,
            Content = a.Content,
            Category = a.Category,
            IsPublished = a.IsPublished,
            PublishedAt = a.PublishedAt,
            ExpiresAt = a.ExpiresAt,
        });
    }

    // POST: Announcement/Edit/5 (Admin)
    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(AnnouncementVM vm)
    {
        var a = db.Announcements.Find(vm.Id);
        if (a == null)
        {
            TempData["Info"] = "Announcement not found.";
            return RedirectToAction(nameof(Manage));
        }

        if (!Categories.Contains(vm.Category))
        {
            ModelState.AddModelError(nameof(AnnouncementVM.Category), "Invalid category.");
        }

        if (vm.ExpiresAt.HasValue && vm.ExpiresAt.Value <= vm.PublishedAt)
        {
            ModelState.AddModelError(nameof(AnnouncementVM.ExpiresAt), "Expiry date must be later than publish date.");
        }

        if (ModelState.IsValid)
        {
            a.Title = vm.Title.Trim();
            a.Content = vm.Content.Trim();
            a.Category = vm.Category;
            a.IsPublished = vm.IsPublished;
            a.PublishedAt = vm.PublishedAt;
            a.ExpiresAt = vm.ExpiresAt;
            db.SaveChanges();

            TempData["Info"] = $"Announcement '{a.Title}' updated.";
            return RedirectToAction(nameof(Manage));
        }

        return View(vm);
    }

    // POST: Announcement/TogglePublish/5 (Admin)
    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult TogglePublish(int id)
    {
        var a = db.Announcements.Find(id);
        if (a != null)
        {
            a.IsPublished = !a.IsPublished;
            db.SaveChanges();
            TempData["Info"] = $"Announcement '{a.Title}' is now {(a.IsPublished ? "Published" : "Draft")}.";
        }
        return RedirectToAction(nameof(Manage));
    }

    // POST: Announcement/Delete/5 (Admin)
    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(int id)
    {
        var a = db.Announcements.Find(id);
        if (a != null)
        {
            db.Announcements.Remove(a);
            db.SaveChanges();
            TempData["Info"] = $"Announcement '{a.Title}' deleted.";
        }
        return RedirectToAction(nameof(Manage));
    }
}
