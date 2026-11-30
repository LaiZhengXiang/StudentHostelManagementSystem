// "global using" = every .cs file in the project can use these namespaces without writing "using".
global using StudentHostelSystem.Models;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();

// Register the DB context with a FILE-BASED SQL Server Express (LocalDB) database.
// AttachDbFilename points to DB.mdf inside the project folder.
// Initial Catalog gives the database a name, which EF needs to CREATE DB.mdf the
// first time a teammate runs Update-Database (DB.mdf is not stored in GitHub).
builder.Services.AddSqlServer<DB>($@"
    Data Source=(LocalDB)\MSSQLLocalDB;
    AttachDbFilename={builder.Environment.ContentRootPath}\DB.mdf;
    Initial Catalog=StudentHostelSystem;
");

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

// =====================================================================================
// TEMPORARY - Development only. DELETE this block once the Security module (login) works.
// Lets the team preview the Admin / Student layouts before real login exists:
//   any page + ?previewRole=Admin | Student | Logout
// It pretends a user is logged in with that role, so User.IsInRole("Admin") etc. work
// exactly like they will with the real cookie login.
// =====================================================================================
if (app.Environment.IsDevelopment())
{
    app.Use(async (ctx, next) =>
    {
        var pick = ctx.Request.Query["previewRole"].ToString();
        if (pick is "Admin" or "Student" or "Logout")
        {
            if (pick == "Logout") ctx.Response.Cookies.Delete("PreviewRole");
            else ctx.Response.Cookies.Append("PreviewRole", pick);
            ctx.Response.Redirect(ctx.Request.Path);
            return;
        }

        var role = ctx.Request.Cookies["PreviewRole"];
        if (role is "Admin" or "Student" && ctx.User.Identity?.IsAuthenticated != true)
        {
            Claim[] claims = [new(ClaimTypes.Name, $"Demo {role}"), new(ClaimTypes.Role, role)];
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Preview"));
        }
        await next();
    });
}

app.UseRouting();
app.UseAuthorization();
app.MapDefaultControllerRoute();
app.Run();
