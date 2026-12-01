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

        modelBuilder.Entity<Student>()
            .HasIndex(s => s.StudentId)
            .IsUnique();

        modelBuilder.Entity<Admin>()
            .HasIndex(a => a.StaffId)
            .IsUnique();

        modelBuilder.Entity<UserToken>()
            .HasOne(t => t.User)
            .WithMany(u => u.Tokens)
            .HasForeignKey(t => t.Email)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Announcement>()
            .HasOne(a => a.CreatedBy)
            .WithMany(ad => ad.Announcements)
            .HasForeignKey(a => a.CreatedByEmail)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

// =====================================================================
// Security, Admin & Student Maintenance, Announcements (Tan Jun Yuing)
// =====================================================================

public class User
{
    [Key, MaxLength(100)]
    public string Email { get; set; } = "";

    [MaxLength(150)]
    public string Hash { get; set; } = "";

    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(25)]
    public string Phone { get; set; } = "";

    [MaxLength(100)]
    public string? PhotoURL { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // Run-time calculated role ("Admin" or "Student"), not stored as a separate property
    [NotMapped]
    public string Role => GetType().Name;

    public List<UserToken> Tokens { get; set; } = [];
}

public class Admin : User
{
    [MaxLength(20)]
    public string? StaffId { get; set; }

    public List<Announcement> Announcements { get; set; } = [];
}

public class Student : User
{
    [MaxLength(20)]
    public string StudentId { get; set; } = "";

    [MaxLength(1)]
    public string Gender { get; set; } = "M";
}

public class UserToken
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string Email { get; set; } = "";

    [MaxLength(100)]
    public string Token { get; set; } = "";

    [MaxLength(30)]
    public string Purpose { get; set; } = "ResetPassword";

    public DateTime ExpiresAt { get; set; }

    public bool IsUsed { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public User User { get; set; } = null!;
}

public class Announcement
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Title { get; set; } = "";

    [MaxLength(2000)]
    public string Content { get; set; } = "";

    [MaxLength(30)]
    public string Category { get; set; } = "General";

    public bool IsPublished { get; set; } = true;

    public DateTime PublishedAt { get; set; } = DateTime.Now;

    public DateTime? ExpiresAt { get; set; }

    [MaxLength(100)]
    public string? CreatedByEmail { get; set; }

    public Admin? CreatedBy { get; set; }
}
