// "global using" = every .cs file in the project can use these namespaces without writing "using".
global using StudentHostelSystem;
global using StudentHostelSystem.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StudentHostelSystem.Services;

var builder = WebApplication.CreateBuilder(args);

// QuestPDF (PDF offer letter) is free under its Community licence for students and small teams
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

// Allow personal secrets in gitignored .env or appsettings.*.local.json
LoadDotEnv(builder.Configuration, builder.Environment.ContentRootPath);
builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json",
    optional: true,
    reloadOnChange: true);

builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();

// Register the DB context with a FILE-BASED SQL Server Express (LocalDB) database.
builder.Services.AddSqlServer<DB>($@"
    Data Source=(LocalDB)\MSSQLLocalDB;
    AttachDbFilename={builder.Environment.ContentRootPath}\DB.mdf;
    Initial Catalog=StudentHostelSystem;
");

builder.Services.AddScoped<Helper>();
builder.Services.AddScoped<BillingVisitorHelper>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<PayPalService>();
builder.Services.AddSingleton<HostelAutomationService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<HostelAutomationService>());
builder.Services.AddSingleton<FacilityService>();
builder.Services.AddHostedService<FacilityBookingBackgroundService>();
builder.Services.AddHttpContextAccessor();

var authBuilder = builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);

        // On every request, check the logged-in user still exists and is still active.
        // If an admin deactivates or deletes the account, the user is logged out immediately
        // instead of staying logged in until the cookie expires (up to 7 days).
        options.Events.OnValidatePrincipal = async ctx =>
        {
            var idText = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var db = ctx.HttpContext.RequestServices.GetRequiredService<DB>();
            var active = int.TryParse(idText, out var id)
                && await db.Users.AnyAsync(u => u.Id == id && u.IsActive);

            if (!active)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    })
    .AddCookie("External", options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromMinutes(15);
    });

var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
    authBuilder.AddGoogle(options =>
    {
        options.SignInScheme = "External";
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
        options.CallbackPath = "/signin-google";
    });
}

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultControllerRoute();
app.MapHub<StudentHostelSystem.Hubs.FacilityHub>("/hubs/facility");

SeedDatabase(app);

app.Run();

static void SeedDatabase(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<DB>();
    var hp = scope.ServiceProvider.GetRequiredService<Helper>();

    db.Database.Migrate();

    if (!db.Admins.Any())
    {
        db.Admins.Add(new Admin
        {
            Email = "admin@shms.edu.my",
            StaffNo = "26ADM10001",
            Name = "Hostel Admin",
            Phone = "+60 12-3456789",
            PasswordHash = hp.HashPassword("Admin123!"),
            PhotoURL = "",
            Role = "Admin",
            IsEmailVerified = true,
            IsActive = true,
            CreatedAt = DateTime.Now,
        });
    }

    if (!db.Students.Any())
    {
        db.Students.Add(new Student
        {
            Email = "student@shms.edu.my",
            StudentNo = "26PMR10001",
            Name = "Demo Student",
            Gender = "M",
            Phone = "+60 11-22334455",
            GraduationDate = DateOnly.FromDateTime(DateTime.Today.AddYears(2)),
            PasswordHash = hp.HashPassword("Student123!"),
            PhotoURL = "",
            Role = "Student",
            IsEmailVerified = true,
            IsActive = true,
            CreatedAt = DateTime.Now,
        });
    }

    db.SaveChanges();

    if (!db.Announcements.Any())
    {
        var admin = db.Admins.OrderBy(a => a.Id).First();
        db.Announcements.AddRange(
            new Announcement
            {
                AdminId = admin.Id,
                Title = "Hostel Registration for Next Semester",
                Content = "Hostel room registration for Semester 2 (Jan - Jun 2027) opens from 1 Jan to 15 Jan 2027. Current residents who wish to stay are reminded to submit their Contract Renewal before 20 Dec 2026.",
                Category = "General",
                IsPublished = true,
                PublishAt = DateTime.Now.AddDays(-1),
                ExpireAt = DateTime.Now.AddMonths(2),
                CreatedAt = DateTime.Now.AddDays(-1),
            },
            new Announcement
            {
                AdminId = admin.Id,
                Title = "Water Supply Interruption",
                Content = "Scheduled water tank maintenance at Block A will take place this Saturday from 9:00 AM to 12:00 PM. Please store sufficient water in advance.",
                Category = "Maintenance",
                IsPublished = true,
                PublishAt = DateTime.Now.AddDays(-3),
                ExpireAt = DateTime.Now.AddDays(14),
                CreatedAt = DateTime.Now.AddDays(-3),
            },
            new Announcement
            {
                AdminId = admin.Id,
                Title = "Online Hostel Fee Payment Available",
                Content = "Students can now settle monthly hostel bills online via PayPal directly from the My Bills page. Receipts are generated automatically upon confirmation.",
                Category = "Finance",
                IsPublished = true,
                PublishAt = DateTime.Now.AddDays(-7),
                ExpireAt = null,
                CreatedAt = DateTime.Now.AddDays(-7),
            }
        );
        db.SaveChanges();
    }

    if (!db.Facilities.Any())
    {
        var facilities = new List<Facility>
        {
            new()
            {
                Name = "Washing Machine 1",
                Type = FacilityTypes.WashingMachine,
                Status = FacilityStatus.Available,
                Description = "Front-load 8kg washing machine located at Block A Ground Floor Laundry Room.",
            },
            new()
            {
                Name = "Washing Machine 2",
                Type = FacilityTypes.WashingMachine,
                Status = FacilityStatus.Available,
                Description = "Front-load 8kg washing machine located at Block B Ground Floor Laundry Room.",
            },
            new()
            {
                Name = "Dryer 1",
                Type = FacilityTypes.Dryer,
                Status = FacilityStatus.Available,
                Description = "High-efficiency heat-pump clothes dryer at Ground Floor Laundry Room.",
            },
            new()
            {
                Name = "Discussion Room 1",
                Type = FacilityTypes.DiscussionRoom,
                Status = FacilityStatus.Available,
                Description = "Air-conditioned group study room (max 6 students) with whiteboard and power outlets.",
            },
            new()
            {
                Name = "Discussion Room 2",
                Type = FacilityTypes.DiscussionRoom,
                Status = FacilityStatus.UnderMaintenance,
                Description = "Air-conditioned study room (currently undergoing projector & AC servicing).",
            },
            new()
            {
                Name = "Badminton Court 1",
                Type = FacilityTypes.BadmintonCourt,
                Status = FacilityStatus.Available,
                Description = "Indoor synthetic badminton court at the Hostel Sports Hall. Non-marking shoes required.",
            },
        };
        db.Facilities.AddRange(facilities);
        db.SaveChanges();

        var slots = new List<TimeSlot>();
        foreach (var fac in facilities)
        {
            // Laundry: 45-min cycles on the hour (08:00-08:45 ... 21:00-21:45)
            // Study rooms & courts: 1-hour slots (08:00-09:00 ... 21:00-22:00)
            var durationMins = fac.Type is FacilityTypes.WashingMachine or FacilityTypes.Dryer ? 45 : 60;
            for (var hour = 8; hour <= 21; hour++)
            {
                var start = new TimeOnly(hour, 0);
                slots.Add(new TimeSlot
                {
                    FacilityId = fac.Id,
                    StartTime = start,
                    EndTime = start.AddMinutes(durationMins),
                });
            }
        }
        db.TimeSlots.AddRange(slots);
        db.SaveChanges();

        var student = db.Students.OrderBy(s => s.Id).FirstOrDefault();
        if (student != null)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var wmSlots = slots.Where(t => t.FacilityId == facilities[0].Id).ToList();
            var courtSlots = slots.Where(t => t.FacilityId == facilities[5].Id).ToList();
            var roomSlots = slots.Where(t => t.FacilityId == facilities[3].Id).ToList();

            var sampleBookings = new List<FacilityBooking>
            {
                new() { StudentId = student.Id, TimeSlotId = wmSlots[10].Id, BookingDate = today.AddDays(-3), Status = BookingStatus.Completed, CheckedInAt = today.AddDays(-3).ToDateTime(wmSlots[10].StartTime), CreatedAt = DateTime.Now.AddDays(-4) }, // 18:00
                new() { StudentId = student.Id, TimeSlotId = wmSlots[12].Id, BookingDate = today.AddDays(-2), Status = BookingStatus.Completed, CheckedInAt = today.AddDays(-2).ToDateTime(wmSlots[12].StartTime), CreatedAt = DateTime.Now.AddDays(-3) }, // 20:00
                new() { StudentId = student.Id, TimeSlotId = courtSlots[10].Id, BookingDate = today.AddDays(-2), Status = BookingStatus.Completed, CheckedInAt = today.AddDays(-2).ToDateTime(courtSlots[10].StartTime), CreatedAt = DateTime.Now.AddDays(-3) }, // 18:00
                new() { StudentId = student.Id, TimeSlotId = courtSlots[11].Id, BookingDate = today.AddDays(-1), Status = BookingStatus.Completed, CheckedInAt = today.AddDays(-1).ToDateTime(courtSlots[11].StartTime), CreatedAt = DateTime.Now.AddDays(-2) }, // 19:00
                new() { StudentId = student.Id, TimeSlotId = roomSlots[6].Id, BookingDate = today.AddDays(-1), Status = BookingStatus.Completed, CheckedInAt = today.AddDays(-1).ToDateTime(roomSlots[6].StartTime), CreatedAt = DateTime.Now.AddDays(-2) }, // 14:00
                new() { StudentId = student.Id, TimeSlotId = wmSlots[12].Id, BookingDate = today.AddDays(1), Status = BookingStatus.Booked, CreatedAt = DateTime.Now }, // Tomorrow 20:00
            };
            db.FacilityBookings.AddRange(sampleBookings);
            db.SaveChanges();
        }
    }
}

static void LoadDotEnv(ConfigurationManager config, string contentRoot)
{
    var aliasMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["GOOGLE_CLIENT_ID"] = "Authentication:Google:ClientId",
        ["GOOGLE_CLIENT_SECRET"] = "Authentication:Google:ClientSecret",
        ["ADMIN_SIGNUP_CODE"] = "Authentication:Google:AdminSignupCode",
        ["EMAIL_SMTP_HOST"] = "Email:SmtpHost",
        ["EMAIL_SMTP_PORT"] = "Email:SmtpPort",
        ["EMAIL_ENABLE_SSL"] = "Email:EnableSsl",
        ["EMAIL_USERNAME"] = "Email:Username",
        ["EMAIL_PASSWORD"] = "Email:Password",
        ["EMAIL_FROM"] = "Email:FromEmail",
        ["EMAIL_FROM_NAME"] = "Email:FromName",
        ["PAYPAL_CLIENT_ID"] = "PayPal:ClientId",
        ["PAYPAL_SECRET"] = "PayPal:Secret",
    };

    string[] candidates =
    [
        Path.GetFullPath(Path.Combine(contentRoot, "..", ".env")),
        Path.Combine(contentRoot, ".env"),
    ];

    var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    foreach (var file in candidates.Where(File.Exists))
    {
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line == "" || line.StartsWith('#')) continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if (val.Length >= 2 && ((val[0] == '"' && val[^1] == '"') || (val[0] == '\'' && val[^1] == '\'')))
            {
                val = val[1..^1];
            }

            if (val == "") continue;

            var mappedKey = aliasMap.TryGetValue(key, out var target)
                ? target
                : key.Replace("__", ":");

            values[mappedKey] = val;
        }
    }

    if (values.Count > 0)
    {
        config.AddInMemoryCollection(values);
    }
}
