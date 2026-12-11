using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Linq.Expressions;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

[Authorize(Roles = "Admin")]
public class StudentController(DB db, Helper hp, IWebHostEnvironment env) : Controller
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
                s.StudentNo.Contains(search) ||
                s.Phone.Contains(search));
        }

        if (gender is "M" or "F")
        {
            q = q.Where(s => s.Gender == gender);
        }

        if (status == "Active") q = q.Where(s => s.IsActive);
        else if (status == "Inactive") q = q.Where(s => !s.IsActive);
        else if (status == "Locked") q = q.Where(s => s.LockoutEnd != null && s.LockoutEnd > DateTime.Now);
        else if (status == "Unverified") q = q.Where(s => !s.IsEmailVerified);

        Expression<Func<Student, object>> fn = sort switch
        {
            "StudentNo" => s => s.StudentNo,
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

        // Facility booking and room application counts per student on this page, used in the Delete warning
        var pageIds = model.Select(s => s.Id).ToList();
        ViewBag.BookingCounts = db.FacilityBookings
            .Where(b => pageIds.Contains(b.StudentId))
            .GroupBy(b => b.StudentId)
            .ToDictionary(g => g.Key, g => g.Count());
        ViewBag.AppCounts = db.RoomApplications
            .Where(a => pageIds.Contains(a.StudentId))
            .GroupBy(a => a.StudentId)
            .ToDictionary(g => g.Key, g => g.Count());

        if (Request.IsAjax())
        {
            return PartialView("_StudentTable", model);
        }

        return View(model);
    }

    // GET: Student/Detail/5
    public IActionResult Detail(int id)
    {
        var s = db.Students.Find(id);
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
            StudentNo = hp.GenerateStudentNo(db),
        });
    }

    // POST: Student/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(StudentCreateVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();
        var sno = string.IsNullOrWhiteSpace(vm.StudentNo)
            ? hp.GenerateStudentNo(db)
            : vm.StudentNo.Trim().ToUpperInvariant();

        if (ModelState.IsValid(nameof(StudentCreateVM.Email)) &&
            db.Users.Any(u => u.Email == email))
        {
            ModelState.AddModelError(nameof(StudentCreateVM.Email), "Email is already registered.");
        }

        if (ModelState.IsValid(nameof(StudentCreateVM.StudentNo)) &&
            db.Students.Any(s => s.StudentNo == sno))
        {
            ModelState.AddModelError(nameof(StudentCreateVM.StudentNo), "Student No is already registered.");
        }

        if (vm.Photo != null && ModelState.IsValid(nameof(StudentCreateVM.Photo)))
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(StudentCreateVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            var photoUrl = vm.Photo != null ? hp.SavePhoto(vm.Photo, "photos") : "";

            db.Students.Add(new Student
            {
                Email = email,
                StudentNo = sno,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
                GraduationDate = vm.GraduationDate,
                Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber),
                PasswordHash = hp.HashPassword(vm.Password),
                PhotoURL = photoUrl,
                Role = "Student",
                IsEmailVerified = vm.IsEmailVerified,
                IsActive = vm.IsActive,
                CreatedAt = DateTime.Now,
            });
            db.SaveChanges();

            TempData["Info"] = $"Student '{vm.Name.Trim()}' ({sno}) created.";
            return RedirectToAction(nameof(Index));
        }

        return View(vm);
    }

    // GET: Student/Edit/5
    public IActionResult Edit(int id)
    {
        var s = db.Students.Find(id);
        if (s == null)
        {
            TempData["Info"] = "Student not found.";
            return RedirectToAction(nameof(Index));
        }

        var (countryCode, localNumber) = hp.SplitPhone(s.Phone);

        var vm = new StudentEditVM
        {
            Id = s.Id,
            Email = s.Email,
            StudentNo = s.StudentNo,
            Name = s.Name,
            Gender = s.Gender,
            GraduationDate = s.GraduationDate,
            PhoneCountry = countryCode,
            PhoneNumber = localNumber,
            IsEmailVerified = s.IsEmailVerified,
            IsActive = s.IsActive,
            NoShowCount = s.NoShowCount,
            BookingBannedUntil = s.BookingBannedUntil,
            PhotoURL = s.PhotoURL,
            LockoutEnd = s.LockoutEnd,
        };

        return View(vm);
    }

    // POST: Student/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(StudentEditVM vm)
    {
        var s = db.Students.Find(vm.Id);
        if (s == null)
        {
            TempData["Info"] = "Student not found.";
            return RedirectToAction(nameof(Index));
        }

        var sno = vm.StudentNo.Trim().ToUpperInvariant();
        if (ModelState.IsValid(nameof(StudentEditVM.StudentNo)) &&
            db.Students.Any(x => x.StudentNo == sno && x.Id != s.Id))
        {
            ModelState.AddModelError(nameof(StudentEditVM.StudentNo), "Student No is already registered.");
        }

        if (vm.Photo != null)
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(StudentEditVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            s.StudentNo = sno;
            s.Name = vm.Name.Trim();
            // Gender is fixed after the account is created (block gender rules depend on it)
            s.GraduationDate = vm.GraduationDate;
            s.Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);
            s.IsEmailVerified = vm.IsEmailVerified;
            s.IsActive = vm.IsActive;
            s.BookingBannedUntil = vm.BookingBannedUntil;

            if (!string.IsNullOrWhiteSpace(vm.NewPassword))
            {
                s.PasswordHash = hp.HashPassword(vm.NewPassword);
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

        vm.Email = s.Email;
        vm.Gender = s.Gender;
        vm.PhotoURL = s.PhotoURL;
        vm.NoShowCount = s.NoShowCount;
        vm.LockoutEnd = s.LockoutEnd;
        return View(vm);
    }

    // POST: Student/ToggleStatus/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ToggleStatus(int id)
    {
        var s = db.Students.Find(id);
        if (s != null)
        {
            s.IsActive = !s.IsActive;
            db.SaveChanges();
            TempData["Info"] = $"Student '{s.Name}' is now {(s.IsActive ? "Active" : "Inactive")}.";
        }
        return RedirectToAction(nameof(Index));
    }

    // POST: Student/Unlock/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Unlock(int id, string? returnUrl)
    {
        var s = db.Students.Find(id);
        if (s != null)
        {
            s.FailedLoginCount = 0;
            s.LockoutEnd = null;
            db.SaveChanges();
            TempData["Info"] = $"Student '{s.Name}' login lockout cleared.";
        }
        return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    // POST: Student/Delete/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(int id)
    {
        var s = db.Students.Find(id);
        if (s == null)
        {
            TempData["Info"] = "Student not found.";
            return RedirectToAction(nameof(Index));
        }

        // Added by Lai Zheng Xiang (Module 5): a student can only be deleted once their hostel
        // stay is finished. While an application is pending or holds a bed, refuse and say why.
        var open = db.RoomApplications.FirstOrDefault(a => a.StudentId == id && AppStatus.Active.Contains(a.Status));
        if (open != null)
        {
            TempData["Info"] = open.Status switch
            {
                AppStatus.Pending => $"Can't delete '{s.Name}': they have a pending application for room {open.RoomId}. Reject it first, then delete.",
                AppStatus.CheckedIn or AppStatus.CheckOutRequested => $"Can't delete '{s.Name}': they are living in room {open.RoomId}. Check them out first, then delete.",
                _ => $"Can't delete '{s.Name}': they have an approved place in room {open.RoomId}. Their application must be cancelled first, then delete.",
            };
            return RedirectToAction(nameof(Index));
        }

        // Bills belong to room applications (Module 6). Deleting the application would also delete
        // its bills and payments, so a student with any billing record is never deleted.
        var bills = db.Bills.Where(b => b.Application.StudentId == id).ToList();
        if (bills.Count > 0)
        {
            var unpaid = bills.Where(b => b.Status != "Paid").Sum(b => b.Amount + b.LateFine);
            TempData["Info"] = unpaid > 0
                ? $"Can't delete '{s.Name}': they still owe RM {unpaid:N2} in unpaid bills. Deactivate the account instead."
                : $"Can't delete '{s.Name}': their {bills.Count} bill(s) and payment records must be kept for the revenue report. Deactivate the account instead.";
            return RedirectToAction(nameof(Index));
        }

        // Only finished history is left (Rejected / Cancelled / CheckedOut). These tables use
        // [DeleteBehavior(Restrict)], so remove the student's records first (the admin was warned).
        var apps = db.RoomApplications.Where(a => a.StudentId == id).ToList();
        var appIds = apps.Select(a => a.Id).ToList();
        db.ContractRenewals.RemoveRange(db.ContractRenewals.Where(r => appIds.Contains(r.ApplicationId)));
        db.RoomSwaps.RemoveRange(db.RoomSwaps.Where(w => w.RequesterId == id || w.TargetStudentId == id));
        db.RoomApplications.RemoveRange(apps);

        var bookings = db.FacilityBookings.Where(b => b.StudentId == id).ToList();
        db.FacilityBookings.RemoveRange(bookings);

        db.Students.Remove(s);
        db.SaveChanges();

        // Delete their files only after the database delete worked
        hp.DeletePhoto(s.PhotoURL, "photos");
        foreach (var a in apps.Where(a => !string.IsNullOrEmpty(a.SignatureURL)))
        {
            var file = Path.Combine(env.ContentRootPath, "App_Data", "signatures", Path.GetFileName(a.SignatureURL!));
            if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
        }

        var extra = new List<string>();
        if (apps.Count > 0) extra.Add($"{apps.Count} old room application(s)");
        if (bookings.Count > 0) extra.Add($"{bookings.Count} facility booking(s)");
        TempData["Info"] = extra.Count == 0
            ? $"Student '{s.Name}' deleted."
            : $"Student '{s.Name}' deleted, with their {string.Join(" and ", extra)}.";
        return RedirectToAction(nameof(Index));
    }
}
