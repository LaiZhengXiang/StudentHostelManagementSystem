using System.Net.Mail;
using StudentHostelSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace StudentHostelSystem.Services;

public class HostelAutomationService(
    IServiceScopeFactory scopeFactory,
    IConfiguration cf,
    ILogger<HostelAutomationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Short initial delay so DB initialization finishes first
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunLateFineAndReminderCheckAsync(sendEmailsForAlreadyOverdue: false, stoppingToken);
                await ExpireNoShowVisitsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "HostelAutomationService iteration skipped or failed.");
            }

            int intervalMinutes = cf.GetValue("HostelSettings:LateCheckIntervalMinutes", 60);
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(5, intervalMinutes)), stoppingToken);
        }
    }

    public async Task<(int UpdatedBills, int EmailsSent, string? EmailNote)> RunLateFineAndReminderCheckAsync(
        bool sendEmailsForAlreadyOverdue,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DB>();
        var nh = scope.ServiceProvider.GetRequiredService<BillingVisitorHelper>();

        var today = DateOnly.FromDateTime(DateTime.Today);
        decimal dailyFine = cf.GetValue("HostelSettings:DailyLateFine", 5.00m);
        decimal maxFine = cf.GetValue("HostelSettings:MaxLateFine", 50.00m);

        var overdueCandidates = await db.Bills
            .Include(b => b.Application).ThenInclude(a => a.Student)
            .Include(b => b.Application).ThenInclude(a => a.Room)
            .Where(b => b.Status != "Paid" && b.DueDate < today)
            .ToListAsync(ct);

        int updated = 0;
        int emailsSent = 0;
        string? emailNote = null;

        foreach (var bill in overdueCandidates)
        {
            int daysLate = today.DayNumber - bill.DueDate.DayNumber;
            decimal expectedFine = Math.Min(maxFine, daysLate * dailyFine);

            bool newlyOverdueOrIncreased = bill.Status != "Overdue" || bill.LateFine != expectedFine;
            if (newlyOverdueOrIncreased)
            {
                bill.Status = "Overdue";
                bill.LateFine = expectedFine;
                updated++;
            }

            if (newlyOverdueOrIncreased || sendEmailsForAlreadyOverdue)
            {
                var student = bill.Application.Student;
                decimal totalDue = bill.Amount + bill.LateFine;

                using var mail = new MailMessage();
                mail.To.Add(new MailAddress(student.Email, student.Name));
                mail.Subject = $"[Overdue Notice] Hostel Bill {bill.BillingMonth} (#{bill.Id})";
                mail.IsBodyHtml = true;
                mail.Body = $@"
                    <p>Dear {System.Net.WebUtility.HtmlEncode(student.Name)},</p>
                    <p>This is an automated reminder that your hostel rent bill for <b>{bill.BillingMonth}</b> (Room {bill.Application.RoomId}) is <b>OVERDUE</b>.</p>
                    <ul>
                        <li>Due Date: <b>{bill.DueDate:dd MMM yyyy}</b> ({daysLate} day(s) overdue)</li>
                        <li>Base Rent: <b>RM {bill.Amount:N2}</b></li>
                        <li>Late Payment Fine: <b style='color:#c0392b;'>RM {bill.LateFine:N2}</b></li>
                        <li>Total Payable: <b>RM {totalDue:N2}</b></li>
                    </ul>
                    <p>Please log in to the Hostel Management System and complete your payment via PayPal to avoid additional daily fines.</p>
                    <p>Regards,<br/>Hostel Management Office</p>";

                if (nh.TrySendEmail(mail, out string err))
                    emailsSent++;
                else
                    emailNote ??= err;
            }
        }

        if (updated > 0)
            await db.SaveChangesAsync(ct);

        return (updated, emailsSent, emailNote);
    }

    public async Task<int> ExpireNoShowVisitsAsync(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DB>();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var nowTime = TimeOnly.FromDateTime(DateTime.Now);
        var visitingEnd = TimeOnly.TryParse(cf["HostelSettings:VisitingEndTime"], out var parsedEnd)
            ? parsedEnd
            : new TimeOnly(20, 0);

        var candidates = await db.VisitRequests
            .Where(v => (v.Status == "Approved" || v.Status == "Pending") &&
                        (v.VisitDate < today || (v.VisitDate == today && nowTime > visitingEnd)))
            .ToListAsync(ct);

        foreach (var v in candidates)
        {
            v.Status = "Expired";
        }

        if (candidates.Count > 0)
            await db.SaveChangesAsync(ct);

        return candidates.Count;
    }
}

