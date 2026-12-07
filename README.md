# Student Hostel Management System

BMIT2023 Web and Mobile Systems assignment — RSD2(S2) Group 1.

> **Using AI to help you code?** Give it [AGENTS.md](AGENTS.md) first. It lists the team rules (ERD, no Fluent API, no Identity, Git workflow).
> The ERD is in [docs/erd/ERD.png](docs/erd/ERD.png).

.NET 10 · ASP.NET Core MVC · EF Core (code-first, data annotations) · SQL Server Express LocalDB (file-based `DB.mdf`) · jQuery · Bootstrap

## Module owners

| Owner | Modules | Entities |
|---|---|---|
| Tan Jun Yuing | Security, Admin & Student Maintenance, Announcements | User, Admin, Student, UserToken, Announcement |
| Lai Zheng Xiang | Block/Unit/Room Maintenance, Room Application & Check-In/Out | Block, Unit, Room, RoomApplication, ContractRenewal, RoomSwap |
| Nelson Henry | Billing & Payment, Visitor Management | Bill, Payment, VisitRequest, Visitor |
| Desmond Ong Li Heng | Facility Maintenance, Facility Booking | Facility, FacilityPhoto, TimeSlot, FacilityBooking |

## First-time setup (each member)

1. Clone the repo and open `StudentHostelSystem.slnx` in Visual Studio 2026.
2. Press Ctrl + F5 to run. On startup the app runs the migrations and creates your own `StudentHostelSystem/DB.mdf` (it is **not** stored in GitHub).
   It also seeds one demo admin (`admin@shms.edu.my`) and one demo student (`student@shms.edu.my`). Their passwords are in the seed block in `Program.cs`.
3. Optional (Google login and OTP emails): create a `.env` file next to `StudentHostelSystem.slnx` with `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET`,
   `EMAIL_USERNAME`, `EMAIL_PASSWORD`, `EMAIL_FROM`. `.env` is git-ignored, so never commit real keys.

## Project conventions (same as the practicals)

- `Models/DB.cs`: the `DB` context class, its `DbSet`s, and all entity classes.
- `Models/ViewModels.cs`: view models with validation attributes.
- Client-side validation scripts are already loaded in `_Layout.cshtml`, so do **not** add `_ValidationScriptsPartial` again.
- UI: wrap page content in `<div class="shms-card">` with a `<div class="shms-card-title">` heading. Use Bootstrap Icons (`<i class="bi bi-..."></i>`, see https://icons.getbootstrap.com). Theme colours live in `wwwroot/css/site.css` (`:root`).
- Roles: **Admin** (blue theme) and **Student** (teal theme), each with its own sidebar menu and dashboard (`Views/Home/_AdminDashboard.cshtml`, `_StudentDashboard.cshtml`). Not logged in = no role: the layout shows only the login/register screen, with no sidebar. Login, Register and Forgot Password pages get this look automatically. Dashboard numbers are sample data, so replace your own card with real queries.
- Sidebar menu: `Views/Shared/_Sidebar.cshtml`. Replace your own `#` links with `asp-controller` / `asp-action`, and add your controller name to `Active(...)`.
- Flash message: set `TempData["Info"] = "..."` before a redirect and the layout will show it.

## Working together (Git)

- Never push straight to `main`. Make a branch: `git checkout -b room-module`.
- Pull often: `git pull origin main`.
- `DB.cs` is shared. Add **only your own** entities and DbSets to keep merge conflicts small.
- Migrations: only one person adds a migration at a time. Pull first, then `Add-Migration <Name>`, then `Update-Database`, then push straight away.
- If your database gets out of sync: `Drop-Database`, then run the app again.
- Never commit uploaded photos (`wwwroot/photos/` is git-ignored), `.env`, or `DB.mdf`.
