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

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<DB>().Database.Migrate();
}

app.Run();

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
