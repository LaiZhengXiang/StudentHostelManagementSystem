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

    // Block, Unit & Room Maintenance (PIC: Lai Zheng Xiang)
    public DbSet<Block> Blocks { get; set; }
    public DbSet<Unit> Units { get; set; }
    public DbSet<Room> Rooms { get; set; }

    // Room Application & Check-In / Check-Out (PIC: Lai Zheng Xiang)
    public DbSet<RoomApplication> RoomApplications { get; set; }
    public DbSet<ContractRenewal> ContractRenewals { get; set; }
    public DbSet<RoomSwap> RoomSwaps { get; set; }

    // Facility Maintenance & Facility Booking (PIC: Desmond Ong Li Heng)
    public DbSet<Facility> Facilities { get; set; }
    public DbSet<FacilityPhoto> FacilityPhotos { get; set; }
    public DbSet<TimeSlot> TimeSlots { get; set; }
    public DbSet<FacilityBooking> FacilityBookings { get; set; }

    // Billing & Payment + Visitor Management (PIC: Nelson Henry)
    public DbSet<Bill> Bills { get; set; }
    public DbSet<Payment> Payments { get; set; }
    public DbSet<VisitRequest> VisitRequests { get; set; }
    public DbSet<Visitor> Visitors { get; set; }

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

    public List<VisitRequest> VisitRequests { get; set; } = [];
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

    // Empty when the admin who posted it has been deleted (shown as "Deleted admin")
    public int? AdminId { get; set; }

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
    // SetNull = deleting the admin keeps their announcements, with AdminId set to empty
    [DeleteBehavior(DeleteBehavior.SetNull)]
    public Admin? Admin { get; set; }
}

// =====================================================================
// Block, Unit & Room Maintenance (Lai Zheng Xiang)
// ID format: Block "A" -> Unit "A-03-01" (floor 3, unit 01) -> Room "A-03-01-A"
// =====================================================================

public class Block
{
    [Key, MaxLength(2)]
    public string Id { get; set; } = "";           // e.g. "A"

    [MaxLength(50)]
    public string Name { get; set; } = "";         // e.g. "Block A"

    [MaxLength(1)]
    public string Gender { get; set; } = "M";      // "M" or "F" (same codes as Student.Gender)

    public List<Unit> Units { get; set; } = [];
}

public class Unit
{
    [Key, MaxLength(8)]
    public string Id { get; set; } = "";           // e.g. "A-03-01"

    [MaxLength(2)]
    public string BlockId { get; set; } = "";

    public int Floor { get; set; }                 // e.g. 3

    [MaxLength(2)]
    public string UnitNo { get; set; } = "";       // e.g. "01"

    [ForeignKey(nameof(BlockId))]
    // Restrict = a block that still has units cannot be deleted
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Block Block { get; set; } = null!;

    public List<Room> Rooms { get; set; } = [];
}

public class Room
{
    [Key, MaxLength(10)]
    public string Id { get; set; } = "";           // e.g. "A-03-01-A"

    [MaxLength(8)]
    public string UnitId { get; set; } = "";

    [MaxLength(1)]
    public string RoomNo { get; set; } = "";       // e.g. "A"

    [MaxLength(6)]
    public string Size { get; set; } = "Single";   // "Single" (1 student) or "Double" (2 students)

    [Precision(8, 2)]
    public decimal Rent { get; set; }              // monthly rent in RM

    [MaxLength(100)]
    public string PhotoURL { get; set; } = "";

    // Set by admin: "Available" or "Maintenance".
    // "Full" is NOT stored: it is counted from approved applications.
    [MaxLength(11)]
    public string Status { get; set; } = "Available";

    [ForeignKey(nameof(UnitId))]
    // Restrict = a unit that still has rooms cannot be deleted
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Unit Unit { get; set; } = null!;

    public List<RoomApplication> Applications { get; set; } = [];
}

// =====================================================================
// Room Application & Check-In / Check-Out (Lai Zheng Xiang)
// =====================================================================

// All the steps an application goes through (one place, so there are no typos)
public static class AppStatus
{
    public const string Pending = "Pending";                      // student applied, waiting for admin
    public const string Rejected = "Rejected";                    // admin said no (RejectReason says why)
    public const string Cancelled = "Cancelled";                  // student cancelled before check-in
    public const string Approved = "Approved";                    // admin said yes, PDF offer letter emailed
    public const string Signed = "Signed";                        // student e-signed the hostel agreement
    public const string CheckedIn = "CheckedIn";                  // admin confirmed key collected
    public const string CheckOutRequested = "CheckOutRequested";  // student asked to leave
    public const string CheckedOut = "CheckedOut";                // admin approved, student has left

    // These applications use up a bed in the room
    public static readonly string[] TakesBed = [Approved, Signed, CheckedIn, CheckOutRequested];

    // Still "open": a student may only have one of these at a time
    public static readonly string[] Active = [Pending, .. TakesBed];

    // The student can still cancel before they check in
    public static readonly string[] CanCancel = [Pending, Approved, Signed];
}

public class RoomApplication
{
    public int Id { get; set; }

    public int StudentId { get; set; }

    [MaxLength(10)]
    public string RoomId { get; set; } = "";

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }          // start + 6 or 12 months, never after graduation

    public DateTime AppliedAt { get; set; } = DateTime.Now;

    [MaxLength(20)]
    public string Status { get; set; } = AppStatus.Pending;

    public DateTime? ApprovedAt { get; set; }      // date printed on the offer letter

    public DateTime? SignedAt { get; set; }        // when the student e-signed the agreement

    [MaxLength(200)]
    public string? RejectReason { get; set; }

    [MaxLength(100)]
    public string? SignatureURL { get; set; }      // file name of the e-signature PNG (App_Data/signatures, not public)

    public DateTime? CheckInAt { get; set; }

    public DateTime? CheckOutAt { get; set; }

    [ForeignKey(nameof(StudentId))]
    // Restrict = a student who has applications cannot be deleted (keeps the history)
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Student Student { get; set; } = null!;

    [ForeignKey(nameof(RoomId))]
    // Restrict = a room that has applications cannot be deleted
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Room Room { get; set; } = null!;

    public List<ContractRenewal> Renewals { get; set; } = [];

    public List<Bill> Bills { get; set; } = [];
}

public class ContractRenewal
{
    public int Id { get; set; }

    public int ApplicationId { get; set; }

    public DateOnly NewEndDate { get; set; }

    [MaxLength(20)]
    public string Status { get; set; } = "Pending";   // Pending / Approved / Rejected / Cancelled

    public DateTime RequestedAt { get; set; } = DateTime.Now;

    [MaxLength(200)]
    public string? RejectReason { get; set; }

    [ForeignKey(nameof(ApplicationId))]
    // Cascade (default) = deleting an application also deletes its renewal requests
    public RoomApplication Application { get; set; } = null!;
}

public class RoomSwap
{
    public int Id { get; set; }

    public int RequesterId { get; set; }           // student who asks to swap

    public int TargetStudentId { get; set; }       // student they want to swap rooms with

    // Rooms at the time of the request, kept as plain text for history
    [MaxLength(10)]
    public string RequesterRoomId { get; set; } = "";

    [MaxLength(10)]
    public string TargetRoomId { get; set; } = "";

    [MaxLength(20)]
    public string Status { get; set; } = "Pending";   // Pending / Accepted / Declined / Cancelled / Approved / Rejected

    public DateTime RequestedAt { get; set; } = DateTime.Now;

    [MaxLength(200)]
    public string? RejectReason { get; set; }

    [ForeignKey(nameof(RequesterId))]
    // Two links to Student: SQL Server only allows this if neither one cascades
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Student Requester { get; set; } = null!;

    [ForeignKey(nameof(TargetStudentId))]
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Student TargetStudent { get; set; } = null!;
}

// =====================================================================
// Facility Maintenance & Facility Booking (Desmond Ong Li Heng)
// =====================================================================

// Broad types, so any new facility fits (e.g. a Pickleball Court is a Sports Court)
public static class FacilityTypes
{
    public const string Laundry = "Laundry Machine";            // washing machines, dryers
    public const string SportsCourt = "Sports Court";           // badminton, pickleball, basketball ...
    public const string StudyRoom = "Study / Discussion Room";
    public const string Other = "Other";

    public static readonly string[] All =
    [
        Laundry,
        SportsCourt,
        StudyRoom,
        Other,
    ];
}

public static class FacilityStatus
{
    public const string Available = "Available";
    public const string UnderMaintenance = "Under Maintenance";

    public static readonly string[] All = [Available, UnderMaintenance];
}

public static class BookingStatus
{
    public const string Booked = "Booked";
    public const string CheckedIn = "Checked In";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    public const string NoShow = "No-Show";

    // These bookings hold the time slot (cannot be double-booked)
    public static readonly string[] Occupied = [Booked, CheckedIn, Completed];

    public static readonly string[] All = [Booked, CheckedIn, Completed, Cancelled, NoShow];
}

public class Facility
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(40)]
    public string Type { get; set; } = FacilityTypes.Laundry;

    [MaxLength(20)]
    public string Status { get; set; } = FacilityStatus.Available;

    [MaxLength(500)]
    public string Description { get; set; } = "";

    public List<FacilityPhoto> Photos { get; set; } = [];

    public List<TimeSlot> TimeSlots { get; set; } = [];
}

public class FacilityPhoto
{
    public int Id { get; set; }

    public int FacilityId { get; set; }

    [MaxLength(100)]
    public string PhotoURL { get; set; } = "";

    [ForeignKey(nameof(FacilityId))]
    public Facility Facility { get; set; } = null!;
}

public class TimeSlot
{
    public int Id { get; set; }

    public int FacilityId { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    [ForeignKey(nameof(FacilityId))]
    public Facility Facility { get; set; } = null!;

    public List<FacilityBooking> Bookings { get; set; } = [];
}

public class FacilityBooking
{
    public int Id { get; set; }

    public int StudentId { get; set; }

    public int TimeSlotId { get; set; }

    public DateOnly BookingDate { get; set; }

    [MaxLength(20)]
    public string Status { get; set; } = BookingStatus.Booked;

    public DateTime? CheckedInAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? ReminderSentAt { get; set; }

    [ForeignKey(nameof(StudentId))]
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Student Student { get; set; } = null!;

    [ForeignKey(nameof(TimeSlotId))]
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public TimeSlot TimeSlot { get; set; } = null!;
}

    // =====================================================================
    // Billing & Payment + Visitor Management (Nelson Henry)
    // =====================================================================

    public class Bill
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey(nameof(Application))]
        public int ApplicationId { get; set; }

        [MaxLength(7)]
        public string BillingMonth { get; set; } = "";

        [Precision(8, 2)]
        public decimal Amount { get; set; }

        [Precision(8, 2)]
        public decimal LateFine { get; set; }

        public DateTime IssuedAt { get; set; }
        public DateOnly DueDate { get; set; }

        [MaxLength(20)]
        public string Status { get; set; } = "Unpaid";

        public RoomApplication Application { get; set; } = null!;
        public Payment? Payment { get; set; }
    }

    public class Payment
    {
        [Key]
        public int Id { get; set; }

        public int BillId { get; set; }

        [Precision(8, 2)]
        public decimal Amount { get; set; }

        public DateTime PaidAt { get; set; }

        [MaxLength(100)]
        public string PayPalTransactionId { get; set; } = "";

        public Bill Bill { get; set; } = null!;
    }

    public class VisitRequest
    {
        [Key]
        public int Id { get; set; }

        public int StudentId { get; set; }

        public DateOnly VisitDate { get; set; }
        public TimeOnly ArrivalTime { get; set; }

        [MaxLength(20)]
        public string ContactPhone { get; set; } = "";

        [MaxLength(20)]
        public string Status { get; set; } = "Pending";

        [MaxLength(64)]
        public string QRToken { get; set; } = "";

        public DateTime? ArrivedAt { get; set; }
        public DateTime CreatedAt { get; set; }

        public Student Student { get; set; } = null!;
        public List<Visitor> Visitors { get; set; } = [];
    }

    public class Visitor
    {
        [Key]
        public int Id { get; set; }

        public int VisitRequestId { get; set; }

        [MaxLength(100)]
        public string Name { get; set; } = "";

        public VisitRequest VisitRequest { get; set; } = null!;
    }

