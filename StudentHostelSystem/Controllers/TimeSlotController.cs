using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StudentHostelSystem.Hubs;
using System.Linq.Expressions;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Time Slot Maintenance (PIC: Desmond Ong Li Heng)
[Authorize(Roles = "Admin")]
public class TimeSlotController(DB db, IHubContext<FacilityHub> hub) : Controller
{
    private void LoadFacilities(int selectedId = 0)
    {
        ViewBag.Facilities = db.Facilities
            .OrderBy(f => f.Type)
            .ThenBy(f => f.Name)
            .Select(f => new SelectListItem($"{f.Name} ({f.Type})", f.Id.ToString(), f.Id == selectedId))
            .ToList();
    }

    // GET: TimeSlot/Index
    public IActionResult Index(
        int? facilityId,
        string? type,
        string? search,
        string? sort = "Facility",
        string? dir = "asc",
        int pageSize = 10,
        int page = 1)
    {
        if (pageSize is not (10 or 20 or 50)) pageSize = 10;
        sort = string.IsNullOrWhiteSpace(sort) ? "Facility" : sort;
        dir = dir == "desc" ? "desc" : "asc";

        ViewBag.FacilityId = facilityId;
        ViewBag.Type = type ?? "";
        ViewBag.Search = search?.Trim() ?? "";
        ViewBag.Sort = sort;
        ViewBag.Dir = dir;
        ViewBag.PageSize = pageSize;

        var q = db.TimeSlots
            .Include(t => t.Facility)
            .AsQueryable();

        if (facilityId.HasValue && facilityId.Value > 0)
        {
            q = q.Where(t => t.FacilityId == facilityId.Value);
        }

        if (!string.IsNullOrEmpty(type) && FacilityTypes.All.Contains(type))
        {
            q = q.Where(t => t.Facility.Type == type);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(t => t.Facility.Name.Contains(s) || t.Facility.Type.Contains(s));
        }

        Expression<Func<TimeSlot, object>> sortExpr = sort switch
        {
            "StartTime" => t => t.StartTime,
            "EndTime" => t => t.EndTime,
            "Type" => t => t.Facility.Type,
            _ => t => t.Facility.Name,
        };

        var sorted = dir == "desc"
            ? q.OrderByDescending(sortExpr).ThenBy(t => t.StartTime)
            : q.OrderBy(sortExpr).ThenBy(t => t.StartTime);

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, pageSize);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, pageSize);
        }

        var slotIds = model.Select(t => t.Id).ToList();
        ViewBag.BookingCounts = db.FacilityBookings
            .Where(b => slotIds.Contains(b.TimeSlotId))
            .GroupBy(b => b.TimeSlotId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(x => x.Key, x => x.Count);

        if (Request.IsAjax())
        {
            return PartialView("_TimeSlotTable", model);
        }

        ViewBag.FacilityList = db.Facilities.OrderBy(f => f.Name).ToList();
        return View(model);
    }

    // GET: TimeSlot/Create?facilityId=1
    public IActionResult Create(int? facilityId)
    {
        LoadFacilities(facilityId ?? 0);
        return View(new TimeSlotVM { FacilityId = facilityId ?? 0 });
    }

    // POST: TimeSlot/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TimeSlotVM vm)
    {
        ValidateSlot(vm);

        if (!ModelState.IsValid)
        {
            LoadFacilities(vm.FacilityId);
            return View(vm);
        }

        var slot = new TimeSlot
        {
            FacilityId = vm.FacilityId,
            StartTime = vm.StartTime,
            EndTime = vm.EndTime,
        };
        db.TimeSlots.Add(slot);
        await db.SaveChangesAsync();

        await BroadcastFacilityUpdate(vm.FacilityId);
        TempData["Info"] = $"Time slot {vm.StartTime:h\\:mm tt} – {vm.EndTime:h\\:mm tt} added.";
        return RedirectToAction(nameof(Index), new { facilityId = vm.FacilityId });
    }

    // GET: TimeSlot/BatchCreate?facilityId=1
    public IActionResult BatchCreate(int? facilityId)
    {
        LoadFacilities(facilityId ?? 0);
        return View(new TimeSlotBatchVM { FacilityId = facilityId ?? 0 });
    }

    // POST: TimeSlot/BatchCreate
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BatchCreate(TimeSlotBatchVM vm)
    {
        if (!db.Facilities.Any(f => f.Id == vm.FacilityId))
        {
            ModelState.AddModelError(nameof(TimeSlotBatchVM.FacilityId), "Please choose a valid facility.");
        }

        if (vm.LastEnd <= vm.FirstStart)
        {
            ModelState.AddModelError(nameof(TimeSlotBatchVM.LastEnd), "End boundary must be later than start time.");
        }

        if (!ModelState.IsValid)
        {
            LoadFacilities(vm.FacilityId);
            return View(vm);
        }

        var existing = db.TimeSlots
            .Where(t => t.FacilityId == vm.FacilityId)
            .ToList();

        var created = 0;
        var skipped = 0;
        var cursor = vm.FirstStart;

        while (true)
        {
            var end = cursor.AddMinutes(vm.DurationMinutes);
            // Guard against wrapping past midnight or exceeding LastEnd
            if (end <= cursor || end > vm.LastEnd) break;

            var overlaps = existing.Any(e => cursor < e.EndTime && end > e.StartTime);
            if (!overlaps)
            {
                var slot = new TimeSlot
                {
                    FacilityId = vm.FacilityId,
                    StartTime = cursor,
                    EndTime = end,
                };
                db.TimeSlots.Add(slot);
                existing.Add(slot);
                created++;
            }
            else
            {
                skipped++;
            }

            var next = end.AddMinutes(vm.BreakMinutes);
            if (next <= cursor) break;
            cursor = next;
        }

        if (created > 0)
        {
            await db.SaveChangesAsync();
            await BroadcastFacilityUpdate(vm.FacilityId);
        }

        TempData["Info"] = created > 0
            ? $"Generated {created} time slot(s)" + (skipped > 0 ? $" ({skipped} overlapping slot(s) skipped)." : ".")
            : "No new slots added (all generated slots overlapped with existing ones or did not fit the window).";

        return RedirectToAction(nameof(Index), new { facilityId = vm.FacilityId });
    }

    // Students who booked this slot and haven't used it yet. Changing the slot would silently move their booking.
    private int UpcomingBookings(int slotId) =>
        db.FacilityBookings.Count(b => b.TimeSlotId == slotId
            && (b.Status == BookingStatus.Booked || b.Status == BookingStatus.CheckedIn));

    // GET: TimeSlot/Edit/5
    public IActionResult Edit(int id)
    {
        var slot = db.TimeSlots.Find(id);
        if (slot == null)
        {
            TempData["Info"] = "Time slot not found.";
            return RedirectToAction(nameof(Index));
        }
        var upcoming = UpcomingBookings(id);
        if (upcoming > 0)
        {
            TempData["Info"] = $"Can't edit this time slot: {upcoming} student(s) have booked it. Add a new slot instead, or wait until their bookings are over.";
            return RedirectToAction(nameof(Index), new { facilityId = slot.FacilityId });
        }

        LoadFacilities(slot.FacilityId);
        return View(new TimeSlotVM
        {
            Id = slot.Id,
            FacilityId = slot.FacilityId,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
        });
    }

    // POST: TimeSlot/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(TimeSlotVM vm)
    {
        var slot = await db.TimeSlots.FindAsync(vm.Id);
        if (slot == null)
        {
            TempData["Info"] = "Time slot not found.";
            return RedirectToAction(nameof(Index));
        }
        var upcoming = UpcomingBookings(slot.Id);
        if (upcoming > 0)
        {
            TempData["Info"] = $"Can't edit this time slot: {upcoming} student(s) have booked it. Add a new slot instead, or wait until their bookings are over.";
            return RedirectToAction(nameof(Index), new { facilityId = slot.FacilityId });
        }

        ValidateSlot(vm);

        if (!ModelState.IsValid)
        {
            LoadFacilities(vm.FacilityId);
            return View(vm);
        }

        var oldFacilityId = slot.FacilityId;
        slot.FacilityId = vm.FacilityId;
        slot.StartTime = vm.StartTime;
        slot.EndTime = vm.EndTime;
        await db.SaveChangesAsync();

        await BroadcastFacilityUpdate(slot.FacilityId);
        if (oldFacilityId != slot.FacilityId)
        {
            await BroadcastFacilityUpdate(oldFacilityId);
        }

        TempData["Info"] = $"Time slot updated to {vm.StartTime:h\\:mm tt} – {vm.EndTime:h\\:mm tt}.";
        return RedirectToAction(nameof(Index), new { facilityId = vm.FacilityId });
    }

    // POST: TimeSlot/Delete/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, int? facilityId)
    {
        var slot = await db.TimeSlots.FindAsync(id);
        if (slot == null)
        {
            TempData["Info"] = "Time slot not found.";
            return RedirectToAction(nameof(Index));
        }

        if (db.FacilityBookings.Any(b => b.TimeSlotId == id))
        {
            TempData["Info"] = "Cannot delete this time slot because it already has booking records.";
            return RedirectToAction(nameof(Index), new { facilityId = facilityId ?? slot.FacilityId });
        }

        var fid = slot.FacilityId;
        db.TimeSlots.Remove(slot);
        await db.SaveChangesAsync();

        await BroadcastFacilityUpdate(fid);
        TempData["Info"] = "Time slot deleted.";
        return RedirectToAction(nameof(Index), new { facilityId = facilityId ?? fid });
    }

    private void ValidateSlot(TimeSlotVM vm)
    {
        if (!db.Facilities.Any(f => f.Id == vm.FacilityId))
        {
            ModelState.AddModelError(nameof(TimeSlotVM.FacilityId), "Please choose a valid facility.");
        }

        if (vm.EndTime <= vm.StartTime)
        {
            ModelState.AddModelError(nameof(TimeSlotVM.EndTime), "End time must be later than start time.");
        }

        if (ModelState.IsValid &&
            db.TimeSlots.Any(t => t.FacilityId == vm.FacilityId
                                  && t.Id != vm.Id
                                  && vm.StartTime < t.EndTime
                                  && vm.EndTime > t.StartTime))
        {
            ModelState.AddModelError(nameof(TimeSlotVM.StartTime), "This time slot overlaps with an existing slot for this facility.");
        }
    }

    private Task BroadcastFacilityUpdate(int facilityId) =>
        hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId,
            date = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),
        });
}
