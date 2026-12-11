using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StudentHostelSystem.Hubs;
using System.Linq.Expressions;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Facility Maintenance (PIC: Desmond Ong Li Heng)
[Authorize(Roles = "Admin")]
public class FacilityController(
    DB db,
    Helper hp,
    FacilityService fs,
    IHubContext<FacilityHub> hub) : Controller
{
    private const string PhotoFolder = "facilities";

    // GET: Facility/Index
    public IActionResult Index(
        string? type,
        string? status,
        string? search,
        string? sort = "Name",
        string? dir = "asc",
        int pageSize = 10,
        int page = 1)
    {
        if (pageSize is not (10 or 20 or 50)) pageSize = 10;
        sort = string.IsNullOrWhiteSpace(sort) ? "Name" : sort;
        dir = dir == "desc" ? "desc" : "asc";

        ViewBag.Type = type ?? "";
        ViewBag.Status = status ?? "";
        ViewBag.Search = search?.Trim() ?? "";
        ViewBag.Sort = sort;
        ViewBag.Dir = dir;
        ViewBag.PageSize = pageSize;

        var q = db.Facilities
            .Include(f => f.Photos)
            .Include(f => f.TimeSlots)
            .AsQueryable();

        if (!string.IsNullOrEmpty(type) && FacilityTypes.All.Contains(type))
        {
            q = q.Where(f => f.Type == type);
        }

        if (!string.IsNullOrEmpty(status) && FacilityStatus.All.Contains(status))
        {
            q = q.Where(f => f.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(f => f.Name.Contains(s) || f.Type.Contains(s) || f.Description.Contains(s));
        }

        Expression<Func<Facility, object>> sortExpr = sort switch
        {
            "Type" => f => f.Type,
            "Status" => f => f.Status,
            "Slots" => f => f.TimeSlots.Count,
            _ => f => f.Name,
        };

        var sorted = dir == "desc"
            ? q.OrderByDescending(sortExpr).ThenBy(f => f.Id)
            : q.OrderBy(sortExpr).ThenBy(f => f.Id);

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, pageSize);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, pageSize);
        }

        var ids = model.Select(f => f.Id).ToList();
        var bookingCounts = db.FacilityBookings
            .Where(b => ids.Contains(b.TimeSlot.FacilityId))
            .GroupBy(b => b.TimeSlot.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(x => x.Key, x => x.Count);
        ViewBag.BookingCounts = bookingCounts;

        if (Request.IsAjax())
        {
            return PartialView("_FacilityTable", model);
        }

        return View(model);
    }

    // GET: Facility/CheckName?name=...&id=0
    public IActionResult CheckName(string? name, int id = 0)
    {
        if (string.IsNullOrWhiteSpace(name)) return Json(true);
        var trimmed = name.Trim();
        return Json(!db.Facilities.Any(f => f.Name == trimmed && f.Id != id));
    }

    // GET: Facility/Detail/5
    public IActionResult Detail(int id)
    {
        var facility = db.Facilities
            .Include(f => f.Photos)
            .Include(f => f.TimeSlots.OrderBy(t => t.StartTime))
            .FirstOrDefault(f => f.Id == id);

        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        ViewBag.QrPayload = fs.GenerateQrPayload(facility.Id);
        ViewBag.HasBookings = db.FacilityBookings.Any(b => b.TimeSlot.FacilityId == id);
        return View(facility);
    }

    // GET: Facility/QrImage/5
    public IActionResult QrImage(int id)
    {
        var facility = db.Facilities.Find(id);
        if (facility == null) return NotFound();

        var checkInUrl = Url.Action("CheckIn", "FacilityBooking", new { code = fs.GenerateQrPayload(id) }, Request.Scheme);
        var payload = string.IsNullOrEmpty(checkInUrl) ? fs.GenerateQrPayload(id) : checkInUrl;
        var png = FacilityService.GenerateQrPng(payload);
        return File(png, "image/png");
    }

    // GET: Facility/QrPoster/5
    public IActionResult QrPoster(int id)
    {
        var facility = db.Facilities.Find(id);
        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        ViewBag.QrPayload = fs.GenerateQrPayload(id);
        return View(facility);
    }

    // GET: Facility/Create
    public IActionResult Create()
    {
        return View(new FacilityVM());
    }

    // POST: Facility/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(FacilityVM vm)
    {
        ValidateFacilityVm(vm);

        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        var facility = new Facility
        {
            Name = vm.Name.Trim(),
            Type = vm.Type,
            Status = vm.Status,
            Description = (vm.Description ?? "").Trim(),
        };

        if (vm.Photos != null)
        {
            foreach (var file in vm.Photos.Where(f => f.Length > 0))
            {
                var saved = hp.SavePhoto(file, PhotoFolder, 800, 600);
                facility.Photos.Add(new FacilityPhoto { PhotoURL = saved });
            }
        }

        db.Facilities.Add(facility);
        db.SaveChanges();

        TempData["Info"] = $"Facility '{facility.Name}' added.";
        return RedirectToAction(nameof(Detail), new { id = facility.Id });
    }

    // GET: Facility/Edit/5
    public IActionResult Edit(int id)
    {
        var facility = db.Facilities
            .Include(f => f.Photos)
            .FirstOrDefault(f => f.Id == id);

        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(new FacilityVM
        {
            Id = facility.Id,
            Name = facility.Name,
            Type = facility.Type,
            Status = facility.Status,
            Description = facility.Description,
            ExistingPhotos = facility.Photos,
        });
    }

    // POST: Facility/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(FacilityVM vm)
    {
        var facility = db.Facilities
            .Include(f => f.Photos)
            .FirstOrDefault(f => f.Id == vm.Id);

        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        ValidateFacilityVm(vm);

        if (!ModelState.IsValid)
        {
            vm.ExistingPhotos = facility.Photos;
            return View(vm);
        }

        var statusChanged = facility.Status != vm.Status;
        var cancelled = statusChanged && vm.Status == FacilityStatus.UnderMaintenance ? CancelUpcomingBookings(facility.Id) : 0;
        facility.Name = vm.Name.Trim();
        facility.Type = vm.Type;
        facility.Status = vm.Status;
        facility.Description = (vm.Description ?? "").Trim();

        if (vm.Photos != null)
        {
            foreach (var file in vm.Photos.Where(f => f.Length > 0))
            {
                var saved = hp.SavePhoto(file, PhotoFolder, 800, 600);
                facility.Photos.Add(new FacilityPhoto { PhotoURL = saved });
            }
        }

        await db.SaveChangesAsync();

        if (statusChanged)
        {
            await hub.Clients.All.SendAsync("SlotUpdated", new
            {
                facilityId = facility.Id,
                date = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),
            });
        }

        TempData["Info"] = $"Facility '{facility.Name}' updated."
            + (cancelled > 0 ? $" {cancelled} upcoming booking(s) were cancelled because it is now Under Maintenance." : "");
        return RedirectToAction(nameof(Detail), new { id = facility.Id });
    }

    // POST: Facility/DeletePhoto/12
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult DeletePhoto(int id)
    {
        var photo = db.FacilityPhotos.Find(id);
        if (photo == null)
        {
            if (Request.IsAjax()) return NotFound();
            return RedirectToAction(nameof(Index));
        }

        var facilityId = photo.FacilityId;
        hp.DeletePhoto(photo.PhotoURL, PhotoFolder);
        db.FacilityPhotos.Remove(photo);
        db.SaveChanges();

        if (Request.IsAjax())
        {
            return Json(new { ok = true, id });
        }

        TempData["Info"] = "Photo removed.";
        return RedirectToAction(nameof(Edit), new { id = facilityId });
    }

    // When a facility goes Under Maintenance, cancel the bookings that haven't happened yet.
    // Otherwise they would turn into No-Shows later and give those students a strike for something they couldn't use.
    private int CancelUpcomingBookings(int facilityId)
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);
        var upcoming = db.FacilityBookings
            .Where(b => b.TimeSlot.FacilityId == facilityId
                && b.Status == BookingStatus.Booked
                && (b.BookingDate > today || (b.BookingDate == today && b.TimeSlot.EndTime > time)))
            .ToList();
        foreach (var b in upcoming)
        {
            b.Status = BookingStatus.Cancelled;
        }
        return upcoming.Count;
    }

    // POST: Facility/ToggleStatus/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(int id, string? returnUrl)
    {
        var facility = await db.Facilities.FindAsync(id);
        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        facility.Status = facility.Status == FacilityStatus.Available
            ? FacilityStatus.UnderMaintenance
            : FacilityStatus.Available;
        var cancelled = facility.Status == FacilityStatus.UnderMaintenance ? CancelUpcomingBookings(facility.Id) : 0;

        await db.SaveChangesAsync();

        await hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId = facility.Id,
            date = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),
        });

        TempData["Info"] = $"'{facility.Name}' is now {facility.Status}."
            + (cancelled > 0 ? $" {cancelled} upcoming booking(s) were cancelled." : "");
        if (Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    // POST: Facility/Delete/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Delete(int id)
    {
        var facility = db.Facilities
            .Include(f => f.Photos)
            .FirstOrDefault(f => f.Id == id);

        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        if (db.FacilityBookings.Any(b => b.TimeSlot.FacilityId == id))
        {
            TempData["Info"] = $"Cannot delete '{facility.Name}' because it has booking records. Set it to Under Maintenance instead.";
            return RedirectToAction(nameof(Index));
        }

        foreach (var photo in facility.Photos)
        {
            hp.DeletePhoto(photo.PhotoURL, PhotoFolder);
        }

        db.Facilities.Remove(facility);
        db.SaveChanges();

        TempData["Info"] = $"Facility '{facility.Name}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    private void ValidateFacilityVm(FacilityVM vm)
    {
        var trimmed = vm.Name?.Trim() ?? "";
        if (ModelState.IsValid(nameof(FacilityVM.Name)) &&
            db.Facilities.Any(f => f.Name == trimmed && f.Id != vm.Id))
        {
            ModelState.AddModelError(nameof(FacilityVM.Name), "A facility with this name already exists.");
        }

        if (!FacilityTypes.All.Contains(vm.Type))
        {
            ModelState.AddModelError(nameof(FacilityVM.Type), "Please choose a valid facility type.");
        }

        if (!FacilityStatus.All.Contains(vm.Status))
        {
            ModelState.AddModelError(nameof(FacilityVM.Status), "Please choose Available or Under Maintenance.");
        }

        if (vm.Photos != null)
        {
            foreach (var file in vm.Photos.Where(f => f.Length > 0))
            {
                var err = hp.ValidatePhoto(file);
                if (err != "")
                {
                    ModelState.AddModelError(nameof(FacilityVM.Photos), $"{file.FileName}: {err}");
                }
            }
        }
    }
}
