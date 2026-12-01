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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>()
            .HasIndex(u => u.Email)
            .IsUnique();

        modelBuilder.Entity<Student>()
            .HasIndex(s => s.StudentNo)
            .IsUnique();

        modelBuilder.Entity<Admin>()
            .HasIndex(a => a.StaffNo)
            .IsUnique();

        modelBuilder.Entity<UserToken>()
            .HasOne(t => t.User)
            .WithMany(u => u.Tokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Announcement>()
            .HasOne(a => a.Admin)
            .WithMany(ad => ad.Announcements)
            .HasForeignKey(a => a.AdminId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// =====================================================================
// Security, Admin & Student Maintenance, Announcements (Tan Jun Yuing)
// =====================================================================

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
    public Admin Admin { get; set; } = null!;
}
