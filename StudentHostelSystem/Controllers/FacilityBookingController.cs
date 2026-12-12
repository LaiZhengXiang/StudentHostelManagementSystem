using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StudentHostelSystem.Hubs;
using System.Linq.Expressions;
using X.PagedList.Extensions;

namespace StudentHostelSystem.Controllers;

// Facility Booking, Calendar, SignalR Live Slots, QR Check-In, No-Show Suspension & Peak Hours Report
// (PIC: Desmond Ong Li Heng)
[Authorize]
public class FacilityBookingController(
    DB db,
    Helper hp,
    FacilityService fs,
    IHubContext<FacilityHub> hub) : Controller
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    // =====================================================================
    // STUDENT: Browse Facilities & Availability
    // =====================================================================

    // GET: FacilityBooking/Index
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Index(string? type, string? search, bool availableOnly = false, int page = 1)
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);

        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        ViewBag.Type = type ?? "";
        ViewBag.Search = search?.Trim() ?? "";
        ViewBag.AvailableOnly = availableOnly;
        ViewBag.Student = student;

        var q = db.Facilities
            .Include(f => f.Photos)
            .Include(f => f.TimeSlots)
            .AsQueryable();

        if (!string.IsNullOrEmpty(type) && FacilityTypes.All.Contains(type))
        {
            q = q.Where(f => f.Type == type);
        }

        if (availableOnly)
        {
            q = q.Where(f => f.Status == FacilityStatus.Available);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(f => f.Name.Contains(s) || f.Type.Contains(s) || f.Description.Contains(s));
        }

        var sorted = q.OrderBy(f => f.Type).ThenBy(f => f.Name);
        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, 9);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, 9);
        }

        // Today's remaining slot count per facility
        var ids = model.Select(f => f.Id).ToList();
        var todayBooked = await db.FacilityBookings
            .Where(b => b.BookingDate == Today
                        && BookingStatus.Occupied.Contains(b.Status)
                        && ids.Contains(b.TimeSlot.FacilityId))
            .GroupBy(b => b.TimeSlot.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        ViewBag.TodayBooked = todayBooked;

        if (Request.IsAjax())
        {
            return PartialView("_FacilityCards", model);
        }

        return View(model);
    }

    // =====================================================================
    // STUDENT: Interactive Calendar & Real-Time Slot Booking
    // =====================================================================

    // GET: FacilityBooking/Book/5?date=2026-12-10
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Book(int id, string? date)
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);

        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        var facility = await db.Facilities
            .Include(f => f.Photos)
            .Include(f => f.TimeSlots.OrderBy(t => t.StartTime))
            .FirstOrDefaultAsync(f => f.Id == id);

        if (facility == null)
        {
            TempData["Info"] = "Facility not found.";
            return RedirectToAction(nameof(Index));
        }

        var selectedDate = DateOnly.TryParse(date, out var parsed) ? parsed : Today;
        if (selectedDate < Today) selectedDate = Today;
        if (selectedDate > Today.AddDays(FacilityService.MaxAdvanceBookingDays))
            selectedDate = Today.AddDays(FacilityService.MaxAdvanceBookingDays);

        ViewBag.SelectedDate = selectedDate;
        ViewBag.MaxDate = Today.AddDays(FacilityService.MaxAdvanceBookingDays);
        ViewBag.Student = student;
        ViewBag.Slots = BuildSlotStatuses(facility, student.Id, selectedDate);

        return View(facility);
    }

    // GET: FacilityBooking/CalendarAvailability?facilityId=1&year=2026&month=12
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> CalendarAvailability(int facilityId, int year, int month)
    {
        if (month < 1 || month > 12 || year < 2020 || year > 2100)
        {
            return BadRequest();
        }

        var facility = await db.Facilities
            .Include(f => f.TimeSlots)
            .FirstOrDefaultAsync(f => f.Id == facilityId);
        if (facility == null) return NotFound();

        var firstDay = new DateOnly(year, month, 1);
        var lastDay = firstDay.AddMonths(1).AddDays(-1);
        var maxDate = Today.AddDays(FacilityService.MaxAdvanceBookingDays);
        var nowTime = TimeOnly.FromDateTime(DateTime.Now);

        var totalSlots = facility.TimeSlots.Count;
        var futureSlotsToday = facility.TimeSlots.Count(t => t.StartTime > nowTime);

        var bookingsByDate = await db.FacilityBookings
            .Where(b => b.TimeSlot.FacilityId == facilityId
                        && b.BookingDate >= firstDay
                        && b.BookingDate <= lastDay
                        && BookingStatus.Occupied.Contains(b.Status))
            .GroupBy(b => b.BookingDate)
            .Select(g => new { Date = g.Key, Count = g.Count(), SlotIds = g.Select(x => x.TimeSlotId).ToList() })
            .ToListAsync();

        var map = bookingsByDate.ToDictionary(x => x.Date);

        var days = new List<object>();
        for (var d = firstDay; d <= lastDay; d = d.AddDays(1))
        {
            var isPast = d < Today;
            var inWindow = d >= Today && d <= maxDate;
            var available = 0;

            if (inWindow && facility.Status == FacilityStatus.Available)
            {
                if (d == Today)
                {
                    var occupiedIds = map.TryGetValue(d, out var entry) ? entry.SlotIds.ToHashSet() : [];
                    available = facility.TimeSlots.Count(t => t.StartTime > nowTime && !occupiedIds.Contains(t.Id));
                }
                else
                {
                    var booked = map.TryGetValue(d, out var entry) ? entry.Count : 0;
                    available = Math.Max(0, totalSlots - booked);
                }
            }

            days.Add(new
            {
                date = d.ToString("yyyy-MM-dd"),
                day = d.Day,
                isPast,
                inWindow,
                isToday = d == Today,
                isMaintenance = facility.Status != FacilityStatus.Available,
                total = d == Today ? futureSlotsToday : totalSlots,
                available,
            });
        }

        return Json(new
        {
            facilityId,
            facilityStatus = facility.Status,
            year,
            month,
            days,
        });
    }

    // GET: FacilityBooking/SlotsPartial?facilityId=1&date=2026-12-10
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> SlotsPartial(int facilityId, string date)
    {
        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null) return Unauthorized();

        var facility = await db.Facilities
            .Include(f => f.TimeSlots.OrderBy(t => t.StartTime))
            .FirstOrDefaultAsync(f => f.Id == facilityId);
        if (facility == null) return NotFound();

        if (!DateOnly.TryParse(date, out var selectedDate))
        {
            selectedDate = Today;
        }

        ViewBag.Facility = facility;
        ViewBag.SelectedDate = selectedDate;
        ViewBag.Student = student;

        var slots = BuildSlotStatuses(facility, student.Id, selectedDate);
        return PartialView("_FacilitySlots", slots);
    }

    // POST: FacilityBooking/BookSlot
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> BookSlot(BookSlotVM vm)
    {
        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null)
        {
            return Request.IsAjax()
                ? Json(new { ok = false, message = "Student account not found." })
                : RedirectToAction("Index", "Home");
        }

        var error = ValidateBookingAttempt(student, vm, out var slot);
        if (error != null)
        {
            if (Request.IsAjax())
            {
                return Json(new { ok = false, message = error });
            }
            TempData["Info"] = error;
            return RedirectToAction(nameof(Book), new { id = vm.FacilityId, date = vm.BookingDate.ToString("yyyy-MM-dd") });
        }

        var booking = new FacilityBooking
        {
            StudentId = student.Id,
            TimeSlotId = slot!.Id,
            BookingDate = vm.BookingDate,
            Status = BookingStatus.Booked,
            CreatedAt = DateTime.Now,
        };
        db.FacilityBookings.Add(booking);
        await db.SaveChangesAsync();

        await hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId = slot.FacilityId,
            date = vm.BookingDate.ToString("yyyy-MM-dd"),
        });

        var msg = $"Booked {slot.Facility.Name} on {vm.BookingDate:ddd, d MMM yyyy} ({slot.StartTime:h\\:mm tt} – {slot.EndTime:h\\:mm tt}).";
        if (Request.IsAjax())
        {
            return Json(new { ok = true, message = msg, bookingId = booking.Id });
        }

        TempData["Info"] = msg;
        return RedirectToAction(nameof(MyBookings));
    }

    // =====================================================================
    // STUDENT: Booking History & Cancellation
    // =====================================================================

    // GET: FacilityBooking/MyBookings
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> MyBookings(string? status, string? search, int pageSize = 10, int page = 1)
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);

        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        if (pageSize is not (10 or 20 or 50)) pageSize = 10;

        ViewBag.Status = status ?? "";
        ViewBag.Search = search?.Trim() ?? "";
        ViewBag.PageSize = pageSize;
        ViewBag.Student = student;

        var q = db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .Where(b => b.StudentId == student.Id);

        if (!string.IsNullOrEmpty(status) && BookingStatus.All.Contains(status))
        {
            q = q.Where(b => b.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(b => b.TimeSlot.Facility.Name.Contains(s) || b.TimeSlot.Facility.Type.Contains(s));
        }

        var sorted = q.OrderByDescending(b => b.BookingDate)
            .ThenByDescending(b => b.TimeSlot.StartTime)
            .ThenByDescending(b => b.Id);

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, pageSize);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, pageSize);
        }

        if (Request.IsAjax())
        {
            return PartialView("_MyBookingsTable", model);
        }

        return View(model);
    }

    // POST: FacilityBooking/Cancel/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Cancel(int id, string? returnUrl)
    {
        var studentId = User.GetUserId();
        var booking = await db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .FirstOrDefaultAsync(b => b.Id == id && b.StudentId == studentId);

        if (booking == null)
        {
            TempData["Info"] = "Booking not found.";
            return RedirectToAction(nameof(MyBookings));
        }

        if (booking.Status != BookingStatus.Booked)
        {
            TempData["Info"] = $"Cannot cancel a booking with status '{booking.Status}'.";
            return RedirectToAction(nameof(MyBookings));
        }

        if (booking.BookingDate.ToDateTime(booking.TimeSlot.StartTime) <= DateTime.Now)
        {
            TempData["Info"] = "Cannot cancel a booking after its start time has passed.";
            return RedirectToAction(nameof(MyBookings));
        }

        booking.Status = BookingStatus.Cancelled;
        await db.SaveChangesAsync();

        await hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId = booking.TimeSlot.FacilityId,
            date = booking.BookingDate.ToString("yyyy-MM-dd"),
        });

        TempData["Info"] = $"Cancelled booking for {booking.TimeSlot.Facility.Name} on {booking.BookingDate:d MMM yyyy}.";
        if (Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction(nameof(MyBookings));
    }

    // =====================================================================
    // STUDENT: QR Code Check-In
    // =====================================================================

    // GET: FacilityBooking/CheckIn?code=...
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> CheckIn(string? code)
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);

        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        var todayBookings = await db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .Where(b => b.StudentId == student.Id
                        && b.BookingDate == Today
                        && (b.Status == BookingStatus.Booked || b.Status == BookingStatus.CheckedIn))
            .OrderBy(b => b.TimeSlot.StartTime)
            .ToListAsync();

        ViewBag.TodayBookings = todayBookings;
        ViewBag.Student = student;

        return View(new QrCheckInVM { Code = code?.Trim() ?? "" });
    }

    // POST: FacilityBooking/CheckIn
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> CheckIn(QrCheckInVM vm)
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);

        var student = await db.Students.FindAsync(User.GetUserId());
        if (student == null) return RedirectToAction("Index", "Home");

        if (!ModelState.IsValid)
        {
            return await ReloadCheckInView(student, vm);
        }

        if (!fs.TryParseQrPayload(vm.Code, out var facilityId))
        {
            ModelState.AddModelError(nameof(QrCheckInVM.Code), "Invalid or unrecognized Facility QR Code.");
            return await ReloadCheckInView(student, vm);
        }

        var facility = await db.Facilities.FindAsync(facilityId);
        if (facility == null)
        {
            ModelState.AddModelError(nameof(QrCheckInVM.Code), "Facility not found for this QR code.");
            return await ReloadCheckInView(student, vm);
        }

        var now = DateTime.Now;
        var bookingsToday = await db.FacilityBookings
            .Include(b => b.TimeSlot)
            .Where(b => b.StudentId == student.Id
                        && b.BookingDate == Today
                        && b.TimeSlot.FacilityId == facilityId
                        && b.Status == BookingStatus.Booked)
            .OrderBy(b => b.TimeSlot.StartTime)
            .ToListAsync();

        if (bookingsToday.Count == 0)
        {
            ModelState.AddModelError(nameof(QrCheckInVM.Code), $"You have no pending booking for {facility.Name} today.");
            return await ReloadCheckInView(student, vm);
        }

        var eligible = bookingsToday.FirstOrDefault(b =>
        {
            var start = b.BookingDate.ToDateTime(b.TimeSlot.StartTime).AddMinutes(-FacilityService.CheckInEarlyMinutes);
            var end = b.BookingDate.ToDateTime(b.TimeSlot.EndTime);
            return now >= start && now <= end;
        });

        if (eligible == null)
        {
            var next = bookingsToday.First();
            var opensAt = next.BookingDate.ToDateTime(next.TimeSlot.StartTime).AddMinutes(-FacilityService.CheckInEarlyMinutes);
            ModelState.AddModelError(nameof(QrCheckInVM.Code),
                $"Your booking for {facility.Name} is {next.TimeSlot.StartTime:h\\:mm tt} – {next.TimeSlot.EndTime:h\\:mm tt}. Check-in opens at {opensAt:h\\:mm tt}.");
            return await ReloadCheckInView(student, vm);
        }

        eligible.Status = BookingStatus.CheckedIn;
        eligible.CheckedInAt = now;
        await db.SaveChangesAsync();

        await hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId,
            date = Today.ToString("yyyy-MM-dd"),
        });

        TempData["Info"] = $"Checked in to {facility.Name} ({eligible.TimeSlot.StartTime:h\\:mm tt} – {eligible.TimeSlot.EndTime:h\\:mm tt})!";
        return RedirectToAction(nameof(MyBookings));
    }

    private async Task<IActionResult> ReloadCheckInView(Student student, QrCheckInVM vm)
    {
        ViewBag.TodayBookings = await db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .Where(b => b.StudentId == student.Id
                        && b.BookingDate == Today
                        && (b.Status == BookingStatus.Booked || b.Status == BookingStatus.CheckedIn))
            .OrderBy(b => b.TimeSlot.StartTime)
            .ToListAsync();
        ViewBag.Student = student;
        return View(vm);
    }

    // =====================================================================
    // ADMIN: Booking Listing, Cancellation, No-Show & Suspension Management
    // =====================================================================

    // GET: FacilityBooking/Manage
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Manage(
        int? facilityId,
        string? status,
        DateOnly? date,
        string? search,
        string? sort = "Date",
        string? dir = "desc",
        int pageSize = 10,
        int page = 1)
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);

        if (pageSize is not (10 or 20 or 50)) pageSize = 10;
        sort = string.IsNullOrWhiteSpace(sort) ? "Date" : sort;
        dir = dir == "asc" ? "asc" : "desc";

        ViewBag.FacilityId = facilityId;
        ViewBag.Status = status ?? "";
        ViewBag.Date = date?.ToString("yyyy-MM-dd") ?? "";
        ViewBag.Search = search?.Trim() ?? "";
        ViewBag.Sort = sort;
        ViewBag.Dir = dir;
        ViewBag.PageSize = pageSize;

        var q = db.FacilityBookings
            .Include(b => b.Student)
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .AsQueryable();

        if (facilityId.HasValue && facilityId.Value > 0)
        {
            q = q.Where(b => b.TimeSlot.FacilityId == facilityId.Value);
        }

        if (!string.IsNullOrEmpty(status) && BookingStatus.All.Contains(status))
        {
            q = q.Where(b => b.Status == status);
        }

        if (date.HasValue)
        {
            q = q.Where(b => b.BookingDate == date.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(b => b.Student.Name.Contains(s)
                             || b.Student.StudentNo.Contains(s)
                             || b.TimeSlot.Facility.Name.Contains(s));
        }

        Expression<Func<FacilityBooking, object>> sortExpr = sort switch
        {
            "Facility" => b => b.TimeSlot.Facility.Name,
            "Student" => b => b.Student.Name,
            "Status" => b => b.Status,
            "Created" => b => b.CreatedAt,
            _ => b => b.BookingDate,
        };

        var sorted = dir == "asc"
            ? q.OrderBy(sortExpr).ThenBy(b => b.TimeSlot.StartTime)
            : q.OrderByDescending(sortExpr).ThenByDescending(b => b.TimeSlot.StartTime);

        if (page < 1) page = 1;
        var model = sorted.ToPagedList(page, pageSize);
        if (page > model.PageCount && model.PageCount > 0)
        {
            model = sorted.ToPagedList(model.PageCount, pageSize);
        }

        if (Request.IsAjax())
        {
            return PartialView("_BookingManageTable", model);
        }

        ViewBag.FacilityList = await db.Facilities.OrderBy(f => f.Name).ToListAsync();
        ViewBag.SuspendedStudents = await db.Students
            .Where(s => s.BookingBannedUntil != null && s.BookingBannedUntil > DateTime.Now)
            .OrderByDescending(s => s.BookingBannedUntil)
            .ToListAsync();

        return View(model);
    }

    // POST: FacilityBooking/AdminCancel/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminCancel(int id, string? returnUrl)
    {
        var booking = await db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .Include(b => b.Student)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (booking == null)
        {
            TempData["Info"] = "Booking not found.";
            return RedirectToAction(nameof(Manage));
        }

        if (booking.Status != BookingStatus.Booked)
        {
            TempData["Info"] = $"Only 'Booked' bookings can be cancelled (current status: {booking.Status}).";
            return RedirectToAction(nameof(Manage));
        }

        booking.Status = BookingStatus.Cancelled;
        await db.SaveChangesAsync();

        await hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId = booking.TimeSlot.FacilityId,
            date = booking.BookingDate.ToString("yyyy-MM-dd"),
        });

        TempData["Info"] = $"Cancelled booking #{booking.Id} for {booking.Student.Name} ({booking.TimeSlot.Facility.Name}).";
        return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Manage));
    }

    // POST: FacilityBooking/MarkNoShow/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> MarkNoShow(int id, string? returnUrl)
    {
        var booking = await db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .Include(b => b.Student)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (booking == null)
        {
            TempData["Info"] = "Booking not found.";
            return RedirectToAction(nameof(Manage));
        }

        if (booking.Status != BookingStatus.Booked)
        {
            TempData["Info"] = $"Only 'Booked' bookings can be marked as No-Show.";
            return RedirectToAction(nameof(Manage));
        }

        // A booking can only be a No-Show once its time slot has started
        var slotStart = booking.BookingDate.ToDateTime(booking.TimeSlot.StartTime);
        if (slotStart > DateTime.Now)
        {
            TempData["Info"] = $"Cannot mark No-Show yet: this booking starts on {slotStart:d MMM yyyy h\\:mm tt}.";
            return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Manage));
        }

        var banned = FacilityService.ApplyNoShow(booking, booking.Student);
        await db.SaveChangesAsync();

        await hub.Clients.All.SendAsync("SlotUpdated", new
        {
            facilityId = booking.TimeSlot.FacilityId,
            date = booking.BookingDate.ToString("yyyy-MM-dd"),
        });

        TempData["Info"] = banned
            ? $"{booking.Student.Name} marked as No-Show (strike #{booking.Student.NoShowCount}) and suspended for {FacilityService.SuspensionDays} days."
            : $"{booking.Student.Name} marked as No-Show (total strikes: {booking.Student.NoShowCount}).";

        return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Manage));
    }

    // POST: FacilityBooking/LiftBan/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> LiftBan(int studentId)
    {
        var student = await db.Students.FindAsync(studentId);
        if (student != null)
        {
            student.BookingBannedUntil = null;
            await db.SaveChangesAsync();
            TempData["Info"] = $"Booking suspension lifted for {student.Name} ({student.StudentNo}).";
        }
        return RedirectToAction(nameof(Manage));
    }

    // POST: FacilityBooking/SendRemindersNow
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SendRemindersNow()
    {
        var (completed, noShows, reminders) = await FacilityService.SyncBookingsAsync(db, hp, hub, forceAllUpcomingReminders: true);
        var emailNote = hp.IsEmailConfigured ? "Email(s) dispatched via SMTP." : "SMTP not configured in .env/appsettings; reminders marked in DB.";
        TempData["Info"] = $"Sync complete: {reminders} reminder(s) processed ({emailNote}), {completed} completed, {noShows} no-show(s).";
        return RedirectToAction(nameof(Manage));
    }

    // =====================================================================
    // ADMIN: Charts (Facility Peak Hours Report)
    // =====================================================================

    // GET: FacilityBooking/PeakHours
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PeakHours()
    {
        await FacilityService.SyncBookingsAsync(db, hp, hub);
        ViewBag.FacilityList = await db.Facilities.OrderBy(f => f.Name).ToListAsync();
        return View();
    }

    // GET: FacilityBooking/PeakHoursData?type=...&facilityId=...&days=30
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PeakHoursData(string? type, int? facilityId, int days = 30)
    {
        var q = db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .AsQueryable();

        if (days > 0)
        {
            var cutoff = Today.AddDays(-days);
            q = q.Where(b => b.BookingDate >= cutoff);
        }

        if (!string.IsNullOrEmpty(type) && FacilityTypes.All.Contains(type))
        {
            q = q.Where(b => b.TimeSlot.Facility.Type == type);
        }

        if (facilityId.HasValue && facilityId.Value > 0)
        {
            q = q.Where(b => b.TimeSlot.FacilityId == facilityId.Value);
        }

        var bookings = await q.ToListAsync();

        var active = bookings.Where(b => b.Status != BookingStatus.Cancelled).ToList();

        // Hourly counts from 07:00 to 22:00 (plus any bookings outside that range)
        var hours = Enumerable.Range(7, 16).ToList();
        var hourlyMap = active
            .GroupBy(b => b.TimeSlot.StartTime.Hour)
            .ToDictionary(g => g.Key, g => g.Count());

        var hourLabels = hours.Select(h => new TimeOnly(h, 0).ToString("h tt")).ToList();
        var hourCounts = hours.Select(h => hourlyMap.GetValueOrDefault(h, 0)).ToList();

        var maxCount = hourCounts.Count > 0 ? hourCounts.Max() : 0;
        var peakHourIndex = maxCount > 0 ? hourCounts.IndexOf(maxCount) : -1;
        var peakHourLabel = peakHourIndex >= 0 ? hourLabels[peakHourIndex] : "N/A";

        // Bookings by Facility Type
        var typeStats = FacilityTypes.All
            .Select(t => new
            {
                type = t,
                count = active.Count(b => b.TimeSlot.Facility.Type == t),
            })
            .ToList();

        // Status breakdown (all bookings including Cancelled)
        var statusStats = BookingStatus.All
            .Select(s => new
            {
                status = s,
                count = bookings.Count(b => b.Status == s),
            })
            .ToList();

        // Top facilities
        var topFacilities = active
            .GroupBy(b => new { b.TimeSlot.FacilityId, b.TimeSlot.Facility.Name, b.TimeSlot.Facility.Type })
            .Select(g => new
            {
                name = g.Key.Name,
                type = g.Key.Type,
                count = g.Count(),
                checkedInOrCompleted = g.Count(b => b.Status is BookingStatus.CheckedIn or BookingStatus.Completed),
                noShow = g.Count(b => b.Status == BookingStatus.NoShow),
            })
            .OrderByDescending(x => x.count)
            .Take(6)
            .ToList();

        var totalBookings = bookings.Count;
        var completedOrCheckedIn = bookings.Count(b => b.Status is BookingStatus.CheckedIn or BookingStatus.Completed);
        var noShowCount = bookings.Count(b => b.Status == BookingStatus.NoShow);

        return Json(new
        {
            totalBookings,
            activeBookings = active.Count,
            peakHourLabel,
            peakHourCount = maxCount,
            checkInRate = active.Count > 0 ? Math.Round(completedOrCheckedIn * 100.0 / active.Count, 1) : 0,
            noShowRate = active.Count > 0 ? Math.Round(noShowCount * 100.0 / active.Count, 1) : 0,
            hourLabels,
            hourCounts,
            typeStats,
            statusStats,
            topFacilities,
        });
    }

    // =====================================================================
    // Shared Helpers
    // =====================================================================

    private List<FacilitySlotStatusVM> BuildSlotStatuses(Facility facility, int studentId, DateOnly date)
    {
        var nowTime = TimeOnly.FromDateTime(DateTime.Now);
        var isToday = date == Today;
        var isPastDate = date < Today;

        var dayBookingsForFacility = db.FacilityBookings
            .Where(b => b.BookingDate == date
                        && b.TimeSlot.FacilityId == facility.Id
                        && BookingStatus.Occupied.Contains(b.Status))
            .ToList();

        var studentOtherBookingsOnDate = db.FacilityBookings
            .Include(b => b.TimeSlot)
            .Where(b => b.StudentId == studentId
                        && b.BookingDate == date
                        && b.TimeSlot.FacilityId != facility.Id
                        && BookingStatus.Occupied.Contains(b.Status))
            .ToList();

        return facility.TimeSlots
            .OrderBy(t => t.StartTime)
            .Select(t =>
            {
                var booking = dayBookingsForFacility.FirstOrDefault(b => b.TimeSlotId == t.Id);
                var overlaps = studentOtherBookingsOnDate.Any(ob =>
                    ob.TimeSlot.StartTime < t.EndTime && ob.TimeSlot.EndTime > t.StartTime);

                return new FacilitySlotStatusVM
                {
                    TimeSlotId = t.Id,
                    StartTime = t.StartTime,
                    EndTime = t.EndTime,
                    IsBooked = booking != null,
                    BookedByMe = booking != null && booking.StudentId == studentId,
                    MyBookingId = booking != null && booking.StudentId == studentId ? booking.Id : null,
                    IsPast = isPastDate || (isToday && t.StartTime <= nowTime),
                    OverlapsMyOtherBooking = overlaps,
                };
            })
            .ToList();
    }

    private string? ValidateBookingAttempt(Student student, BookSlotVM vm, out TimeSlot? slot)
    {
        slot = null;

        if (student.BookingBannedUntil.HasValue && student.BookingBannedUntil.Value > DateTime.Now)
        {
            return $"Your facility booking privileges are suspended until {student.BookingBannedUntil.Value:d MMM yyyy h\\:mm tt} due to repeated no-shows.";
        }

        if (vm.BookingDate < Today || vm.BookingDate > Today.AddDays(FacilityService.MaxAdvanceBookingDays))
        {
            return $"Bookings can only be made from today up to {FacilityService.MaxAdvanceBookingDays} days in advance.";
        }

        var targetSlot = db.TimeSlots
            .Include(t => t.Facility)
            .FirstOrDefault(t => t.Id == vm.TimeSlotId && t.FacilityId == vm.FacilityId);

        if (targetSlot == null)
        {
            return "Selected time slot does not exist.";
        }

        if (targetSlot.Facility.Status != FacilityStatus.Available)
        {
            return $"{targetSlot.Facility.Name} is currently {targetSlot.Facility.Status}.";
        }

        if (vm.BookingDate == Today && targetSlot.StartTime <= TimeOnly.FromDateTime(DateTime.Now))
        {
            return "Cannot book a time slot that has already started or passed.";
        }

        // 1. No Double Booking on this exact slot & date
        var slotTaken = db.FacilityBookings.Any(b =>
            b.TimeSlotId == targetSlot.Id
            && b.BookingDate == vm.BookingDate
            && BookingStatus.Occupied.Contains(b.Status));

        if (slotTaken)
        {
            return "Sorry, this time slot was just booked by another student.";
        }

        // 2. Daily Limit per Facility (max 3 occupied bookings per facility per day)
        var facilityBookingsToday = db.FacilityBookings.Count(b =>
            b.StudentId == student.Id
            && b.BookingDate == vm.BookingDate
            && b.TimeSlot.FacilityId == targetSlot.FacilityId
            && BookingStatus.Occupied.Contains(b.Status));

        if (facilityBookingsToday >= FacilityService.MaxBookingsPerFacilityPerDay)
        {
            return $"Daily limit reached: you can only book {FacilityService.MaxBookingsPerFacilityPerDay} slots per facility per day.";
        }

        // 3. No overlapping booking for the same student across any facility at the same time
        var overlapping = db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .FirstOrDefault(b =>
                b.StudentId == student.Id
                && b.BookingDate == vm.BookingDate
                && BookingStatus.Occupied.Contains(b.Status)
                && b.TimeSlot.StartTime < targetSlot.EndTime
                && b.TimeSlot.EndTime > targetSlot.StartTime);

        if (overlapping != null)
        {
            return $"You already have an overlapping booking for {overlapping.TimeSlot.Facility.Name} ({overlapping.TimeSlot.StartTime:h\\:mm tt} – {overlapping.TimeSlot.EndTime:h\\:mm tt}).";
        }

        slot = targetSlot;
        return null;
    }
}
