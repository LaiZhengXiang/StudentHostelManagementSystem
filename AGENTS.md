# Team rules — read this first (for people AND AI assistants)

This is a BMIT2023 group assignment: **Student Hostel Management System**.
If you are an AI assistant (Claude, ChatGPT, Copilot, Cursor...), follow every rule below.
If a request breaks one of them, say so instead of doing it.

## Before you start any work

1. `git checkout main` then `git pull origin main`
2. Make your own branch: `git checkout -b <your-module>`. **Never push to `main`.** It is protected, so open a pull request instead.
3. Run the app (Ctrl + F5). It runs `db.Database.Migrate()` on startup, so new tables are created automatically.
   If the database is out of sync: Package Manager Console → `Drop-Database`, then run the app again.

## Must-follow rules (from the assignment spec)

- .NET 10 **ASP.NET Core MVC**, EF Core **code-first** with migrations, SQL Server Express **LocalDB file-based `DB.mdf`**.
- **Data annotations only, NO Fluent API.** Do not add `OnModelCreating`. Use `[Key]`, `[ForeignKey]`, `[MaxLength]`, `[Precision]`,
  `[Index(nameof(X), IsUnique = true)]` (on the class), and `[DeleteBehavior(DeleteBehavior.Restrict)]` (on the navigation property).
- **NO ASP.NET Core Identity.** Login is manual cookie auth. Use `Helper.SignInAsync`, `Helper.HashPassword` / `VerifyPassword`, and
  `[Authorize(Roles = "Admin")]` / `[Authorize(Roles = "Student")]`.
- Validation on **both client and server**: put validation attributes in **view models** (`Models/ViewModels.cs`) and check `ModelState.IsValid`.
- Only two roles: **Admin** and **Student**. There is no Guest role.
- Every member must be able to explain their own code at the demo. Don't paste code you don't understand.

## The ERD is the source of truth

- The entity diagram is `docs/erd/ERD.png`. Entity names, field names and types must match it.
- Use `int Id` as the primary key for users. `StudentNo` / `StaffNo` / `Email` are unique, but they are **not** the key.
- Need a new field? Ask Lai Zheng Xiang first, then update `docs/erd/make_erd.py` in the same pull request.

## Code conventions (same as the lecturer's practicals)

- `Models/DB.cs` holds the `DB` class, its `DbSet`s and all entity classes. Add **only your own** entities.
- `Helper.cs` holds shared helpers (photos, email, OTP, password, sign-in). Reuse them; don't copy them.
- Flash message: `TempData["Info"] = "...";` before a redirect.
- UI: Bootstrap 5 + Bootstrap Icons, `<div class="shms-card">` with `<div class="shms-card-title">`. Theme colours are in `wwwroot/css/site.css`.
- Sidebar links: `Views/Shared/_Sidebar.cshtml`. Replace only your own `#` links.

## Migrations

Only one person adds a migration at a time: pull `main` → `Add-Migration <Name>` → run the app → push straight away.
Never edit or delete someone else's migration.

## Never commit

- `DB.mdf` / `.ldf`, `bin/`, `obj/`, `.vs/`
- `.env`, `appsettings.*.local.json` (passwords, Google keys, SMTP)
- Uploaded files in `wwwroot/photos/` (already git-ignored). Use plain, school-appropriate test images only.

## Module owners

| Owner | Entities |
|---|---|
| Tan Jun Yuing | User, Admin, Student, UserToken, Announcement |
| Lai Zheng Xiang | Block, Unit, Room, RoomApplication, ContractRenewal, RoomSwap |
| Nelson Henry | Bill, Payment, VisitRequest, Visitor |
| Desmond Ong Li Heng | Facility, FacilityPhoto, TimeSlot, FacilityBooking |

Don't change another member's files without asking them.
