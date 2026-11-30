// "global using" = every .cs file in the project can use these namespaces without writing "using".
global using StudentHostelSystem.Models;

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
app.UseRouting();
app.UseAuthorization();
app.MapDefaultControllerRoute();
app.Run();
