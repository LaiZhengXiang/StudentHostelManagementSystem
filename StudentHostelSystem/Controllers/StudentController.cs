using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Linq.Expressions;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

[Authorize(Roles = "Admin")]
public class StudentController(DB db, Helper hp) : Controller
{
    // GET: Student/Index
    public IActionResult Index(string? search, string? gender, string? status, string? sort, string? dir, int page = 1)
    {
        search = search?.Trim() ?? "";
        gender ??= "";
        status ??= "";

        ViewBag.Search = search;
        ViewBag.Gender = gender;
        ViewBag.Status = status;
        ViewBag.Sort = sort;
        ViewBag.Dir = dir;

        var q = db.Students.AsQueryable();

        if (search != "")
        {
            q = q.Where(s =>
                s.Name.Contains(search) ||
                s.Email.Contains(search) ||
                s.StudentId.Contains(search) ||
                s.Phone.Contains(search));
        }

        if (gender is "M" or "F")
        {
            q = q.Where(s => s.Gender == gender);
        }

        if (status == "Active") q = q.Where(s => s.IsActive);
        else if (status == "Inactive") q = q.Where(s => !s.IsActive);

        Expression<Func<Student, object>> fn = sort switch
        {
            "StudentId" => s => s.StudentId,
            "Name" => s => s.Name,
            "Email" => s => s.Email,
            "Gender" => s => s.Gender,
            "Status" => s => s.IsActive,
            _ => s => s.CreatedAt,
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
            return PartialView("_StudentTable", model);
        }

        return View(model);
    }

    // GET: Student/Detail?email=...
    public IActionResult Detail(string? email)
    {
        var s = db.Students.Find(email);
        if (s == null)
        {
            TempData["Info"] = "Student not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(s);
    }

    // GET: Student/Create
    public IActionResult Create()
    {
        return View(new StudentCreateVM
        {
            StudentId = hp.GenerateStudentId(db),
        });
    }

    // POST: Student/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(StudentCreateVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();
        var sid = string.IsNullOrWhiteSpace(vm.StudentId)
            ? hp.GenerateStudentId(db)
            : vm.StudentId.Trim().ToUpperInvariant();

        if (ModelState.IsValid(nameof(StudentCreateVM.Email)) &&
            db.Users.Any(u => u.Email == email))
        {
            ModelState.AddModelError(nameof(StudentCreateVM.Email), "Email is already registered.");
        }

        if (ModelState.IsValid(nameof(StudentCreateVM.StudentId)) &&
            db.Students.Any(s => s.StudentId == sid))
        {
            ModelState.AddModelError(nameof(StudentCreateVM.StudentId), "Student ID is already registered.");
        }

        if (vm.Photo != null && ModelState.IsValid(nameof(StudentCreateVM.Photo)))
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(StudentCreateVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            var photoUrl = vm.Photo != null ? hp.SavePhoto(vm.Photo, "photos") : null;

            db.Students.Add(new Student
            {
                Email = email,
                StudentId = sid,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
                Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber),
                Hash = hp.HashPassword(vm.Password),
                PhotoURL = photoUrl,
                IsActive = vm.IsActive,
                CreatedAt = DateTime.Now,
            });
            db.SaveChanges();

            TempData["Info"] = $"Student '{vm.Name.Trim()}' ({sid}) created.";
            return RedirectToAction(nameof(Index));
        }

        return View(vm);
    }

    // GET: Student/Edit?email=...
    public IActionResult Edit(string? email)
    {
        var s = db.Students.Find(email);
        if (s == null)
        {
            TempData["Info"] = "Student not found.";
            return RedirectToAction(nameof(Index));
        }

        var (countryCode, localNumber) = hp.SplitPhone(s.Phone);

        var vm = new StudentEditVM
        {
            Email = s.Email,
            StudentId = s.StudentId,
            Name = s.Name,
            Gender = s.Gender,
            PhoneCountry = countryCode,
            PhoneNumber = localNumber,
            IsActive = s.IsActive,
            PhotoURL = s.PhotoURL,
        };

        return View(vm);
    }

    // POST: Student/Edit
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(StudentEditVM vm)
    {
        var s = db.Students.Find(vm.Email);
        if (s == null)
        {
            TempData["Info"] = "Student not found.";
            return RedirectToAction(nameof(Index));
        }

        var sid = vm.StudentId.Trim().ToUpperInvariant();
        if (ModelState.IsValid(nameof(StudentEditVM.StudentId)) &&
            db.Students.Any(x => x.StudentId == sid && x.Email != s.Email))
        {
            ModelState.AddModelError(nameof(StudentEditVM.StudentId), "Student ID is already registered.");
        }

        if (vm.Photo != null)
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(StudentEditVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            s.StudentId = sid;
            s.Name = vm.Name.Trim();
            s.Gender = vm.Gender;
            s.Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);
            s.IsActive = vm.IsActive;

            if (!string.IsNullOrWhiteSpace(vm.NewPassword))
            {
                s.Hash = hp.HashPassword(vm.NewPassword);
            }

            if (vm.Photo != null)
            {
                hp.DeletePhoto(s.PhotoURL, "photos");
                s.PhotoURL = hp.SavePhoto(vm.Photo, "photos");
            }

            db.SaveChanges();

            TempData["Info"] = $"Student '{s.Name}' updated.";
            return RedirectToAction(nameof(Index));
        }

        vm.PhotoURL = s.PhotoURL;
        return View(vm);
    }

    // POST: Student/ToggleStatus
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ToggleStatus(string? email)
    {
        var s = db.Students.Find(email);
        if (s != null)
        {
            s.IsActive = !s.IsActive;
            db.SaveChanges();
            TempData["Info"] = $"Student '{s.Name}' is now {(s.IsActive ? "Active" : "Inactive")}.";
        }
        return RedirectToAction(nameof(Index));
    }

    // POST: Student/Delete
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(string? email)
    {
        var s = db.Students.Find(email);
        if (s != null)
        {
            hp.DeletePhoto(s.PhotoURL, "photos");
            db.Students.Remove(s);
            db.SaveChanges();
            TempData["Info"] = $"Student '{s.Name}' deleted.";
        }
        return RedirectToAction(nameof(Index));
    }
}
