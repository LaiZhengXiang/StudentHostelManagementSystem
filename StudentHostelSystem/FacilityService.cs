using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using StudentHostelSystem.Hubs;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace StudentHostelSystem;

// Shared business logic for Facility QR codes, booking lifecycle sync,
// no-show suspension, and email reminders (PIC: Desmond Ong Li Heng).
public class FacilityService(IConfiguration cfg)
{
    public const int MaxBookingsPerFacilityPerDay = 3;   // e.g. 3 hours of badminton in one day
    public const int MaxAdvanceBookingDays = 14;
    public const int CheckInEarlyMinutes = 15;
    public const int NoShowSuspensionThreshold = 3;
    public const int SuspensionDays = 7;
    public const int ReminderMinutesBefore = 60;

    private string QrSecret => cfg["Facility:QrSecret"] ?? "SHMS-Facility-QR-Secret-2026";

    // Generates deterministic signed QR payload: "SHMS-FAC:{facilityId}:{hmac12}"
    public string GenerateQrPayload(int facilityId)
    {
        var sig = ComputeSignature(facilityId);
        return $"SHMS-FAC:{facilityId}:{sig}";
    }

    public bool TryParseQrPayload(string? input, out int facilityId)
    {
        facilityId = 0;
        if (string.IsNullOrWhiteSpace(input)) return false;

        var raw = input.Trim();

        // Also support full URL if scanned with an external QR reader (e.g. .../CheckIn?code=SHMS-FAC:1:abc)
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
            if (query.TryGetValue("code", out var codeVal))
            {
                raw = codeVal.ToString().Trim();
            }
        }

        var parts = raw.Split(':');
        if (parts.Length != 3 || !parts[0].Equals("SHMS-FAC", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!int.TryParse(parts[1], out facilityId) || facilityId <= 0)
        {
            return false;
        }

        var expected = ComputeSignature(facilityId);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(parts[2].ToUpperInvariant()),
            Encoding.UTF8.GetBytes(expected));
    }

    private string ComputeSignature(int facilityId)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(QrSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"facility:{facilityId}"));
        return Convert.ToHexString(hash)[..12];
    }

    public static byte[] GenerateQrPng(string payload, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data);
        return png.GetGraphic(pixelsPerModule);
    }

    // Applies No-Show strike + 7-day suspension on every 3rd no-show
    public static bool ApplyNoShow(FacilityBooking booking, Student student)
    {
        booking.Status = BookingStatus.NoShow;
        student.NoShowCount += 1;

        if (student.NoShowCount % NoShowSuspensionThreshold == 0)
        {
            student.BookingBannedUntil = DateTime.Now.AddDays(SuspensionDays);
            return true;
        }

        return false;
    }

    // Completes finished check-ins, marks missed bookings as No-Show, and sends due email reminders.
    public static async Task<(int Completed, int NoShows, int RemindersSent)> SyncBookingsAsync(
        DB db,
        Helper hp,
        IHubContext<FacilityHub>? hub,
        bool forceAllUpcomingReminders = false,
        CancellationToken ct = default)
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var changedFacilities = new HashSet<(int FacilityId, DateOnly Date)>();

        // 1. Mark Checked-In bookings past EndTime as Completed
        var activeCheckedIn = await db.FacilityBookings
            .Include(b => b.TimeSlot)
            .Where(b => b.Status == BookingStatus.CheckedIn && b.BookingDate <= today)
            .ToListAsync(ct);

        int completed = 0;
        foreach (var b in activeCheckedIn)
        {
            if (b.BookingDate.ToDateTime(b.TimeSlot.EndTime) <= now)
            {
                b.Status = BookingStatus.Completed;
                completed++;
                changedFacilities.Add((b.TimeSlot.FacilityId, b.BookingDate));
            }
        }

        // 2. Mark Booked bookings past EndTime as No-Show (and apply suspension)
        var expiredBooked = await db.FacilityBookings
            .Include(b => b.TimeSlot)
            .Include(b => b.Student)
            .Where(b => b.Status == BookingStatus.Booked && b.BookingDate <= today)
            .ToListAsync(ct);

        int noShows = 0;
        var noShowNotices = new List<(string Email, string StudentName, string FacilityName, DateOnly Date, TimeOnly Start, int Count, DateTime? BannedUntil)>();

        foreach (var b in expiredBooked)
        {
            if (b.BookingDate.ToDateTime(b.TimeSlot.EndTime) <= now)
            {
                var banned = ApplyNoShow(b, b.Student);
                noShows++;
                changedFacilities.Add((b.TimeSlot.FacilityId, b.BookingDate));

                var facilityName = await db.Facilities
                    .Where(f => f.Id == b.TimeSlot.FacilityId)
                    .Select(f => f.Name)
                    .FirstOrDefaultAsync(ct) ?? "Facility";

                noShowNotices.Add((
                    b.Student.Email,
                    b.Student.Name,
                    facilityName,
                    b.BookingDate,
                    b.TimeSlot.StartTime,
                    b.Student.NoShowCount,
                    banned ? b.Student.BookingBannedUntil : null));
            }
        }

        // 3. Send Email Reminders for upcoming Booked slots (within next 60 mins, or all upcoming today/tomorrow if forced by Admin)
        var reminderCutoff = forceAllUpcomingReminders
            ? now.AddHours(24)
            : now.AddMinutes(ReminderMinutesBefore);
        var maxDate = DateOnly.FromDateTime(reminderCutoff);

        var dueBookings = await db.FacilityBookings
            .Include(b => b.TimeSlot).ThenInclude(t => t.Facility)
            .Include(b => b.Student)
            .Where(b => b.Status == BookingStatus.Booked
                        && b.ReminderSentAt == null
                        && b.BookingDate >= today
                        && b.BookingDate <= maxDate)
            .ToListAsync(ct);

        int remindersSent = 0;
        foreach (var b in dueBookings)
        {
            var slotStart = b.BookingDate.ToDateTime(b.TimeSlot.StartTime);
            if (slotStart > now && slotStart <= reminderCutoff)
            {
                b.ReminderSentAt = now;
                remindersSent++;

                if (hp.IsEmailConfigured && !string.IsNullOrWhiteSpace(b.Student.Email))
                {
                    try
                    {
                        var subject = $"Booking Reminder: {b.TimeSlot.Facility.Name} at {b.TimeSlot.StartTime:hh\\:mm tt}";
                        var body = BuildReminderEmail(b);
                        await hp.SendEmailAsync(b.Student.Email, subject, body);
                    }
                    catch
                    {
                        // Keep ReminderSentAt recorded so failed SMTP doesn't loop every minute
                    }
                }
            }
        }

        if (completed > 0 || noShows > 0 || remindersSent > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        if (hp.IsEmailConfigured)
        {
            foreach (var n in noShowNotices)
            {
                if (string.IsNullOrWhiteSpace(n.Email)) continue;
                try
                {
                    var subject = n.BannedUntil.HasValue
                        ? "Facility Booking Suspended Due to Repeated No-Shows"
                        : "Facility Booking Marked as No-Show";
                    await hp.SendEmailAsync(n.Email, subject, BuildNoShowEmail(n.StudentName, n.FacilityName, n.Date, n.Start, n.Count, n.BannedUntil));
                }
                catch
                {
                    // Ignore SMTP failures in background loop
                }
            }
        }

        if (hub != null && changedFacilities.Count > 0)
        {
            foreach (var (facilityId, date) in changedFacilities)
            {
                await hub.Clients.All.SendAsync("SlotUpdated", new
                {
                    facilityId,
                    date = date.ToString("yyyy-MM-dd"),
                }, ct);
            }
        }

        return (completed, noShows, remindersSent);
    }

    private static string BuildReminderEmail(FacilityBooking b)
    {
        var name = WebUtility.HtmlEncode(b.Student.Name);
        var fac = WebUtility.HtmlEncode(b.TimeSlot.Facility.Name);
        var type = WebUtility.HtmlEncode(b.TimeSlot.Facility.Type);
        return $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:auto;border:1px solid #e4e9f2;border-radius:12px;padding:24px;">
                <h2 style="color:#0e9f8f;margin-top:0;">Upcoming Facility Booking Reminder</h2>
                <p>Hi <strong>{name}</strong>,</p>
                <p>This is a friendly reminder for your upcoming hostel facility booking:</p>
                <table style="width:100%;border-collapse:collapse;margin:16px 0;background:#f4f7fc;border-radius:8px;">
                    <tr><td style="padding:8px 12px;color:#6b7489;">Facility</td><td style="padding:8px 12px;font-weight:600;">{fac} ({type})</td></tr>
                    <tr><td style="padding:8px 12px;color:#6b7489;">Date</td><td style="padding:8px 12px;font-weight:600;">{b.BookingDate:ddd, d MMM yyyy}</td></tr>
                    <tr><td style="padding:8px 12px;color:#6b7489;">Time Slot</td><td style="padding:8px 12px;font-weight:600;">{b.TimeSlot.StartTime:h\:mm tt} – {b.TimeSlot.EndTime:h\:mm tt}</td></tr>
                </table>
                <p>Please remember to <strong>scan the facility QR code</strong> from the <em>QR Check-In</em> page when you arrive (check-in opens {CheckInEarlyMinutes} minutes before your slot). Failure to check in will be recorded as a <strong>No-Show</strong>.</p>
                <p style="color:#6b7489;font-size:12px;margin-bottom:0;">Student Hostel Management System (SHMS)</p>
            </div>
            """;
    }

    private static string BuildNoShowEmail(string studentName, string facilityName, DateOnly date, TimeOnly start, int count, DateTime? bannedUntil)
    {
        var name = WebUtility.HtmlEncode(studentName);
        var fac = WebUtility.HtmlEncode(facilityName);
        var banBlock = bannedUntil.HasValue
            ? $"<p style=\"color:#c92a2a;font-weight:600;\">Because you have reached {NoShowSuspensionThreshold} No-Shows, your facility booking access is suspended until {bannedUntil.Value:d MMM yyyy h:mm tt}.</p>"
            : $"<p>You currently have <strong>{count % NoShowSuspensionThreshold} / {NoShowSuspensionThreshold}</strong> No-Show strike(s) toward a {SuspensionDays}-day booking suspension.</p>";

        return $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:auto;border:1px solid #e4e9f2;border-radius:12px;padding:24px;">
                <h2 style="color:#c92a2a;margin-top:0;">Facility Booking No-Show Notice</h2>
                <p>Hi <strong>{name}</strong>,</p>
                <p>You did not check in for your booked slot at <strong>{fac}</strong> on <strong>{date:d MMM yyyy}</strong> ({start:h\:mm tt}), so it has been marked as <strong>No-Show</strong>.</p>
                {banBlock}
                <p style="color:#6b7489;font-size:12px;margin-bottom:0;">Student Hostel Management System (SHMS)</p>
            </div>
            """;
    }
}

public class FacilityBookingBackgroundService(
    IServiceScopeFactory scopeFactory,
    IHubContext<FacilityHub> hubContext) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait briefly on startup before running first sync
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<DB>();
                var hp = scope.ServiceProvider.GetRequiredService<Helper>();
                await FacilityService.SyncBookingsAsync(db, hp, hubContext, false, stoppingToken);
            }
            catch
            {
                // Avoid crashing the hosted service on transient DB errors
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
