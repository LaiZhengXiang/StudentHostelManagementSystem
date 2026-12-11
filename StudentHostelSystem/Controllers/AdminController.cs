using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Linq.Expressions;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController(DB db, Helper hp) : Controller
{
    // GET: Admin/Index
    public IActionResult Index(string? search, string? status, string? sort, string? dir, int page = 1)
    {
        search = search?.Trim() ?? "";
        status ??= "";

        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.Sort = sort;
        ViewBag.Dir = dir;

        var q = db.Admins.AsQueryable();

        if (search != "")
        {
            q = q.Where(a =>
                a.Name.Contains(search) ||
                a.Email.Contains(search) ||
                (a.StaffNo != null && a.StaffNo.Contains(search)) ||
                a.Phone.Contains(search));
        }

        if (status == "Active") q = q.Where(a => a.IsActive);
        else if (status == "Inactive") q = q.Where(a => !a.IsActive);
        else if (status == "Locked") q = q.Where(a => a.LockoutEnd != null && a.LockoutEnd > DateTime.Now);

        Expression<Func<Admin, object>> fn = sort switch
        {
            "StaffNo" => a => a.StaffNo ?? "",
            "Name" => a => a.Name,
            "Email" => a => a.Email,
            "Status" => a => a.IsActive,
            _ => a => a.CreatedAt,
        };

        var sorted = dir == "asc" ? q.OrderBy(fn) : q.OrderByDescending(fn);

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, 10);

        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, 10);
        }

        // Announcement count per admin on this page, used in the Delete warning
        var pageIds = model.Select(a => a.Id).ToList();
        ViewBag.AnnouncementCounts = db.Announcements
            .Where(n => n.AdminId != null && pageIds.Contains(n.AdminId.Value))
            .GroupBy(n => n.AdminId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        if (Request.IsAjax())
        {
            return PartialView("_AdminTable", model);
        }

        return View(model);
    }

    // GET: Admin/Create
    public IActionResult Create()
    {
        return View(new AdminCreateVM
        {
            StaffNo = hp.GenerateAdminNo(db),
        });
    }

    // POST: Admin/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(AdminCreateVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();
        var staffNo = string.IsNullOrWhiteSpace(vm.StaffNo)
            ? hp.GenerateAdminNo(db)
            : vm.StaffNo.Trim().ToUpperInvariant();

        if (ModelState.IsValid(nameof(AdminCreateVM.Email)) &&
            db.Users.Any(u => u.Email == email))
        {
            ModelState.AddModelError(nameof(AdminCreateVM.Email), "Email is already registered.");
        }

        if (ModelState.IsValid(nameof(AdminCreateVM.StaffNo)) &&
            db.Admins.Any(a => a.StaffNo == staffNo))
        {
            ModelState.AddModelError(nameof(AdminCreateVM.StaffNo), "Staff No is already registered.");
        }

        if (vm.Photo != null && ModelState.IsValid(nameof(AdminCreateVM.Photo)))
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(AdminCreateVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            var photoUrl = vm.Photo != null ? hp.SavePhoto(vm.Photo, "photos") : "";

            db.Admins.Add(new Admin
            {
                Email = email,
                StaffNo = staffNo,
                Name = vm.Name.Trim(),
                Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber),
                PasswordHash = hp.HashPassword(vm.Password),
                PhotoURL = photoUrl,
                Role = "Admin",
                IsEmailVerified = true,
                IsActive = vm.IsActive,
                CreatedAt = DateTime.Now,
            });
            db.SaveChanges();

            TempData["Info"] = $"Admin '{vm.Name.Trim()}' ({staffNo}) created.";
            return RedirectToAction(nameof(Index));
        }

        return View(vm);
    }

    // GET: Admin/Edit/5
    public IActionResult Edit(int id)
    {
        var a = db.Admins.Find(id);
        if (a == null)
        {
            TempData["Info"] = "Admin not found.";
            return RedirectToAction(nameof(Index));
        }

        var (countryCode, localNumber) = hp.SplitPhone(a.Phone);

        var vm = new AdminEditVM
        {
            Id = a.Id,
            Email = a.Email,
            StaffNo = a.StaffNo ?? "",
            Name = a.Name,
            PhoneCountry = countryCode,
            PhoneNumber = localNumber,
            IsEmailVerified = a.IsEmailVerified,
            IsActive = a.IsActive,
            PhotoURL = a.PhotoURL,
            LockoutEnd = a.LockoutEnd,
        };

        return View(vm);
    }

    // POST: Admin/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(AdminEditVM vm)
    {
        var a = db.Admins.Find(vm.Id);
        if (a == null)
        {
            TempData["Info"] = "Admin not found.";
            return RedirectToAction(nameof(Index));
        }

        var staffNo = vm.StaffNo.Trim().ToUpperInvariant();
        if (ModelState.IsValid(nameof(AdminEditVM.StaffNo)) &&
            db.Admins.Any(x => x.StaffNo == staffNo && x.Id != a.Id))
        {
            ModelState.AddModelError(nameof(AdminEditVM.StaffNo), "Staff No is already registered.");
        }

        if (a.Id == User.GetUserId() && !vm.IsActive)
        {
            ModelState.AddModelError(nameof(AdminEditVM.IsActive), "You cannot deactivate your own account.");
        }

        if (vm.Photo != null)
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(AdminEditVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            a.StaffNo = staffNo;
            a.Name = vm.Name.Trim();
            a.Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);
            a.IsEmailVerified = vm.IsEmailVerified;
            a.IsActive = vm.IsActive;

            if (!string.IsNullOrWhiteSpace(vm.NewPassword))
            {
                a.PasswordHash = hp.HashPassword(vm.NewPassword);
            }

            if (vm.Photo != null)
            {
                hp.DeletePhoto(a.PhotoURL, "photos");
                a.PhotoURL = hp.SavePhoto(vm.Photo, "photos");
            }

            db.SaveChanges();

            TempData["Info"] = $"Admin '{a.Name}' updated.";
            return RedirectToAction(nameof(Index));
        }

        vm.Email = a.Email;
        vm.PhotoURL = a.PhotoURL;
        vm.LockoutEnd = a.LockoutEnd;
        return View(vm);
    }

    // POST: Admin/Unlock/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Unlock(int id, string? returnUrl)
    {
        var a = db.Admins.Find(id);
        if (a != null)
        {
            a.FailedLoginCount = 0;
            a.LockoutEnd = null;
            db.SaveChanges();
            TempData["Info"] = $"Admin '{a.Name}' login lockout cleared.";
        }
        return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    // POST: Admin/ToggleStatus/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ToggleStatus(int id)
    {
        if (id == User.GetUserId())
        {
            TempData["Info"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        var a = db.Admins.Find(id);
        if (a != null)
        {
            a.IsActive = !a.IsActive;
            db.SaveChanges();
            TempData["Info"] = $"Admin '{a.Name}' is now {(a.IsActive ? "Active" : "Inactive")}.";
        }
        return RedirectToAction(nameof(Index));
    }

    // POST: Admin/Delete/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(int id)
    {
        if (id == User.GetUserId())
        {
            TempData["Info"] = "You cannot delete your own account.";
            return RedirectToAction(nameof(Index));
        }

        var a = db.Admins.Find(id);
        if (a != null)
        {
            // Their announcements stay: AdminId is set to empty (DeleteBehavior.SetNull),
            // and they show "Posted by: Deleted admin". The admin was warned with the count.
            var posts = db.Announcements.Count(ann => ann.AdminId == a.Id);

            hp.DeletePhoto(a.PhotoURL, "photos");
            db.Admins.Remove(a);
            db.SaveChanges();
            TempData["Info"] = posts == 0
                ? $"Admin '{a.Name}' deleted."
                : $"Admin '{a.Name}' deleted. Their {posts} announcement(s) now show 'Deleted admin'.";
        }
        return RedirectToAction(nameof(Index));
    }
}
