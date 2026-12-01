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
                (a.StaffId != null && a.StaffId.Contains(search)) ||
                a.Phone.Contains(search));
        }

        if (status == "Active") q = q.Where(a => a.IsActive);
        else if (status == "Inactive") q = q.Where(a => !a.IsActive);

        Expression<Func<Admin, object>> fn = sort switch
        {
            "StaffId" => a => a.StaffId ?? "",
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
            StaffId = hp.GenerateAdminId(db),
        });
    }

    // POST: Admin/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(AdminCreateVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();
        var staffId = string.IsNullOrWhiteSpace(vm.StaffId)
            ? hp.GenerateAdminId(db)
            : vm.StaffId.Trim().ToUpperInvariant();

        if (ModelState.IsValid(nameof(AdminCreateVM.Email)) &&
            db.Users.Any(u => u.Email == email))
        {
            ModelState.AddModelError(nameof(AdminCreateVM.Email), "Email is already registered.");
        }

        if (ModelState.IsValid(nameof(AdminCreateVM.StaffId)) &&
            db.Admins.Any(a => a.StaffId == staffId))
        {
            ModelState.AddModelError(nameof(AdminCreateVM.StaffId), "Staff ID is already registered.");
        }

        if (vm.Photo != null && ModelState.IsValid(nameof(AdminCreateVM.Photo)))
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(AdminCreateVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            var photoUrl = vm.Photo != null ? hp.SavePhoto(vm.Photo, "photos") : null;

            db.Admins.Add(new Admin
            {
                Email = email,
                StaffId = staffId,
                Name = vm.Name.Trim(),
                Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber),
                Hash = hp.HashPassword(vm.Password),
                PhotoURL = photoUrl,
                IsActive = vm.IsActive,
                CreatedAt = DateTime.Now,
            });
            db.SaveChanges();

            TempData["Info"] = $"Admin '{vm.Name.Trim()}' ({staffId}) created.";
            return RedirectToAction(nameof(Index));
        }

        return View(vm);
    }

    // GET: Admin/Edit?email=...
    public IActionResult Edit(string? email)
    {
        var a = db.Admins.Find(email);
        if (a == null)
        {
            TempData["Info"] = "Admin not found.";
            return RedirectToAction(nameof(Index));
        }

        var (countryCode, localNumber) = hp.SplitPhone(a.Phone);

        var vm = new AdminEditVM
        {
            Email = a.Email,
            StaffId = a.StaffId ?? "",
            Name = a.Name,
            PhoneCountry = countryCode,
            PhoneNumber = localNumber,
            IsActive = a.IsActive,
            PhotoURL = a.PhotoURL,
        };

        return View(vm);
    }

    // POST: Admin/Edit
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(AdminEditVM vm)
    {
        var a = db.Admins.Find(vm.Email);
        if (a == null)
        {
            TempData["Info"] = "Admin not found.";
            return RedirectToAction(nameof(Index));
        }

        var staffId = vm.StaffId.Trim().ToUpperInvariant();
        if (ModelState.IsValid(nameof(AdminEditVM.StaffId)) &&
            db.Admins.Any(x => x.StaffId == staffId && x.Email != a.Email))
        {
            ModelState.AddModelError(nameof(AdminEditVM.StaffId), "Staff ID is already registered.");
        }

        if (a.Email == User.Identity?.Name && !vm.IsActive)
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
            a.StaffId = staffId;
            a.Name = vm.Name.Trim();
            a.Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);
            a.IsActive = vm.IsActive;

            if (!string.IsNullOrWhiteSpace(vm.NewPassword))
            {
                a.Hash = hp.HashPassword(vm.NewPassword);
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

        vm.PhotoURL = a.PhotoURL;
        return View(vm);
    }

    // POST: Admin/ToggleStatus
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ToggleStatus(string? email)
    {
        if (email == User.Identity?.Name)
        {
            TempData["Info"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        var a = db.Admins.Find(email);
        if (a != null)
        {
            a.IsActive = !a.IsActive;
            db.SaveChanges();
            TempData["Info"] = $"Admin '{a.Name}' is now {(a.IsActive ? "Active" : "Inactive")}.";
        }
        return RedirectToAction(nameof(Index));
    }

    // POST: Admin/Delete
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(string? email)
    {
        if (email == User.Identity?.Name)
        {
            TempData["Info"] = "You cannot delete your own account.";
            return RedirectToAction(nameof(Index));
        }

        var a = db.Admins.Find(email);
        if (a != null)
        {
            hp.DeletePhoto(a.PhotoURL, "photos");
            db.Admins.Remove(a);
            db.SaveChanges();
            TempData["Info"] = $"Admin '{a.Name}' deleted.";
        }
        return RedirectToAction(nameof(Index));
    }
}
