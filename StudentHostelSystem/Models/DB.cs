using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentHostelSystem.Models;

// The database context: EF Core's "door" to the database.
// Each DbSet<T> below becomes one table in DB.mdf.
public class DB(DbContextOptions options) : DbContext(options)
{
    // Security, Admin & Student Maintenance, Announcements (PIC: Tan Jun Yuing)
    public DbSet<User> Users { get; set; }
    public DbSet<Admin> Admins { get; set; }
    public DbSet<Student> Students { get; set; }
    public DbSet<UserToken> UserTokens { get; set; }
    public DbSet<Announcement> Announcements { get; set; }

    // No OnModelCreating / Fluent API: the spec requires data annotations.
    // Unique indexes use [Index] on the class, delete rules use [DeleteBehavior] on the navigation.
}

// =====================================================================
// Security, Admin & Student Maintenance, Announcements (Tan Jun Yuing)
// =====================================================================

[Index(nameof(Email), IsUnique = true)]   // no two users can share an email
public class User
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string Email { get; set; } = "";

    [MaxLength(150)]
    public string PasswordHash { get; set; } = "";

    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(100)]
    public string PhotoURL { get; set; } = "";

    [MaxLength(20)]
    public string Role { get; set; } = "";

    public bool IsEmailVerified { get; set; }

    public int FailedLoginCount { get; set; }

    public DateTime? LockoutEnd { get; set; }

    [MaxLength(100)]
    public string? GoogleId { get; set; }

    [MaxLength(25)]
    public string Phone { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public List<UserToken> Tokens { get; set; } = [];
}

[Index(nameof(StaffNo), IsUnique = true)]
public class Admin : User
{
    public Admin()
    {
        Role = "Admin";
    }

    [MaxLength(20)]
    public string? StaffNo { get; set; }

    public List<Announcement> Announcements { get; set; } = [];
}

[Index(nameof(StudentNo), IsUnique = true)]
public class Student : User
{
    public Student()
    {
        Role = "Student";
    }

    [MaxLength(20)]
    public string StudentNo { get; set; } = "";

    [MaxLength(1)]
    public string Gender { get; set; } = "M";

    public DateOnly GraduationDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(3));

    public int NoShowCount { get; set; }

    public DateTime? BookingBannedUntil { get; set; }
}

public class UserToken
{
    public int Id { get; set; }

    public int UserId { get; set; }

    [MaxLength(100)]
    public string Code { get; set; } = "";

    [MaxLength(30)]
    public string Purpose { get; set; } = "ResetPassword";

    public DateTime ExpiresAt { get; set; }

    public bool IsUsed { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;
}

public class Announcement
{
    public int Id { get; set; }

    public int AdminId { get; set; }

    [MaxLength(120)]
    public string Title { get; set; } = "";

    [MaxLength(2000)]
    public string Content { get; set; } = "";

    [MaxLength(30)]
    public string Category { get; set; } = "General";

    public bool IsPublished { get; set; } = true;

    public DateTime PublishAt { get; set; } = DateTime.Now;

    public DateTime? ExpireAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [ForeignKey(nameof(AdminId))]
    // Restrict = an admin who still has announcements cannot be deleted
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Admin Admin { get; set; } = null!;
}
