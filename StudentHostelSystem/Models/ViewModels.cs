using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace StudentHostelSystem.Models;

// Full email only: something@domain.ending (e.g. name@gmail.com, not name@gmail)
public static class EmailRules
{
    public const string Pattern = @"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$";
    public const string ErrorMessage = "Enter a full email address, e.g. name@gmail.com.";
}

public static class PasswordRules
{
    public const string Pattern = @"^(?=.*[A-Z])(?=.*[^A-Za-z0-9\s]).{8,100}$";
    public const string ErrorMessage = "Password must be at least 8 characters and include at least 1 uppercase letter and 1 symbol.";
}

[AttributeUsage(AttributeTargets.Property)]
public class CountryPhoneAttribute : ValidationAttribute, IClientModelValidator
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var str = value?.ToString();
        if (string.IsNullOrWhiteSpace(str)) return ValidationResult.Success;

        var countryProp = validationContext.ObjectType.GetProperty("PhoneCountry");
        var countryCode = countryProp?.GetValue(validationContext.ObjectInstance)?.ToString();

        var err = Helper.ValidatePhoneNumber(countryCode, str);
        return err == "" ? ValidationResult.Success : new ValidationResult(err);
    }

    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes.TryAdd("data-val", "true");
        context.Attributes.TryAdd("data-val-countryphone", "Invalid phone number format for the selected country.");
    }
}

// =====================================================================
// Security ViewModels (PIC: Tan Jun Yuing)
// =====================================================================

public class LoginVM
{
    [Required(ErrorMessage = "Enter your email or student ID.")]
    [StringLength(100, ErrorMessage = "Email or student ID is too long.")]
    [DisplayName("Email or Student ID")]
    public string EmailOrStudentId { get; set; } = "";

    // No length rule on login: like most sites, a wrong password just says "incorrect".
    [Required(ErrorMessage = "Enter your password.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DisplayName("Remember Me")]
    public bool RememberMe { get; set; }
}

public class RegisterVM
{
    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    [Remote("CheckEmail", "Account", ErrorMessage = "Email is already registered.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required(ErrorMessage = "{0} is required."), DataType(DataType.Date)]
    [DisplayName("Expected Graduation Date")]
    public DateOnly GraduationDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(3));

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    [DataType(DataType.Password)]
    [DisplayName("Confirm Password")]
    public string Confirm { get; set; } = "";

    [DisplayName("Profile Photo (optional)")]
    public IFormFile? Photo { get; set; }
}

public class VerifyEmailVM
{
    [Required(ErrorMessage = "{0} is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), RegularExpression(@"^\d{6}$", ErrorMessage = "Enter the 6-digit OTP code sent to your email.")]
    [DisplayName("6-Digit OTP Code")]
    public string Code { get; set; } = "";
}

public class GoogleRegisterVM
{
    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required(ErrorMessage = "{0} is required."), DataType(DataType.Date)]
    [DisplayName("Expected Graduation Date")]
    public DateOnly GraduationDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(3));

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";
}

public class UpdatePasswordVM
{
    public bool HasPassword { get; set; } = true;

    [DataType(DataType.Password)]
    [DisplayName("Current Password")]
    public string? Current { get; set; }

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    [DisplayName("New Password")]
    public string New { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [Compare(nameof(New), ErrorMessage = "Passwords do not match.")]
    [DataType(DataType.Password)]
    [DisplayName("Confirm New Password")]
    public string Confirm { get; set; } = "";
}

public class UpdateProfileVM
{
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public string? IdentifierLabel { get; set; }
    public string? IdentifierValue { get; set; }

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string? Gender { get; set; }

    [DataType(DataType.Date)]
    [DisplayName("Expected Graduation Date")]
    public DateOnly? GraduationDate { get; set; }

    public string? PhotoURL { get; set; }

    [DisplayName("Change Photo")]
    public IFormFile? Photo { get; set; }
}

public class ResetPasswordVM
{
    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    public string Email { get; set; } = "";
}

public class ResetPasswordConfirmVM
{
    [Required(ErrorMessage = "{0} is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "{0} is required.")]
    public string Token { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    [DisplayName("New Password")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    [DataType(DataType.Password)]
    [DisplayName("Confirm Password")]
    public string ConfirmPassword { get; set; } = "";
}

// =====================================================================
// Admin & Student Maintenance ViewModels (PIC: Tan Jun Yuing)
// =====================================================================

public class StudentCreateVM
{
    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    [Remote("CheckEmail", "Account", ErrorMessage = "Email is already registered.")]
    public string Email { get; set; } = "";

    [StringLength(20, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Student No (auto-generated if blank)")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Student No must be 5-20 letters/digits.")]
    [Remote("CheckStudentNo", "Account", ErrorMessage = "Student No is already registered.")]
    public string? StudentNo { get; set; }

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required(ErrorMessage = "{0} is required."), DataType(DataType.Date)]
    [DisplayName("Graduation Date")]
    public DateOnly GraduationDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(3));

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DisplayName("Email Verified")]
    public bool IsEmailVerified { get; set; } = true;

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

    [DisplayName("Profile Photo (optional)")]
    public IFormFile? Photo { get; set; }
}

public class StudentEditVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "{0} is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(20, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Student No")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Student No must be 5-20 letters/digits.")]
    [Remote("CheckStudentNo", "Account", AdditionalFields = nameof(Id), ErrorMessage = "Student No is already registered.")]
    public string StudentNo { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required(ErrorMessage = "{0} is required."), DataType(DataType.Date)]
    [DisplayName("Graduation Date")]
    public DateOnly GraduationDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(3));

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [DisplayName("Email Verified")]
    public bool IsEmailVerified { get; set; } = true;

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

    // Shown on the Edit page with an "Unlock Now" button while the account is locked
    public DateTime? LockoutEnd { get; set; }

    public int NoShowCount { get; set; }

    [DataType(DataType.DateTime)]
    [DisplayName("Booking Banned Until (optional)")]
    public DateTime? BookingBannedUntil { get; set; }

    [StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    [DisplayName("Reset Password (leave blank to keep)")]
    public string? NewPassword { get; set; }

    public string? PhotoURL { get; set; }

    [DisplayName("Replace Photo")]
    public IFormFile? Photo { get; set; }
}

public class AdminCreateVM
{
    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [RegularExpression(EmailRules.Pattern, ErrorMessage = EmailRules.ErrorMessage)]
    [Remote("CheckEmail", "Account", ErrorMessage = "Email is already registered.")]
    public string Email { get; set; } = "";

    [StringLength(20, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Admin / Staff No (auto-generated if blank)")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Staff No must be 5-20 letters/digits.")]
    [Remote("CheckStaffNo", "Account", ErrorMessage = "Staff No is already registered.")]
    public string? StaffNo { get; set; }

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

    [DisplayName("Profile Photo (optional)")]
    public IFormFile? Photo { get; set; }
}

public class AdminEditVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "{0} is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(20, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Admin / Staff No")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Staff No must be 5-20 letters/digits.")]
    [Remote("CheckStaffNo", "Account", AdditionalFields = nameof(Id), ErrorMessage = "Staff No is already registered.")]
    public string StaffNo { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(100, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(5, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required(ErrorMessage = "{0} is required."), StringLength(18, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [DisplayName("Email Verified")]
    public bool IsEmailVerified { get; set; } = true;

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

    // Shown on the Edit page with an "Unlock Now" button while the account is locked
    public DateTime? LockoutEnd { get; set; }

    [StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    [DisplayName("Reset Password (leave blank to keep)")]
    public string? NewPassword { get; set; }

    public string? PhotoURL { get; set; }

    [DisplayName("Replace Photo")]
    public IFormFile? Photo { get; set; }
}

// =====================================================================
// Announcements ViewModels (PIC: Tan Jun Yuing)
// =====================================================================

public class AnnouncementVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "{0} is required."), StringLength(120, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(2000, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    public string Content { get; set; } = "";

    [Required(ErrorMessage = "{0} is required."), StringLength(30, ErrorMessage = "{0} can\'t be longer than {1} characters.")]
    public string Category { get; set; } = "General";

    [DisplayName("Published")]
    public bool IsPublished { get; set; } = true;

    [Required(ErrorMessage = "{0} is required."), DataType(DataType.DateTime)]
    [DisplayName("Publish Date & Time")]
    public DateTime PublishAt { get; set; } = DateTime.Now;

    [DataType(DataType.DateTime)]
    [DisplayName("Expiry Date & Time (optional)")]
    public DateTime? ExpireAt { get; set; }
}

// =====================================================================
// Block, Unit & Room Maintenance ViewModels (PIC: Lai Zheng Xiang)
// =====================================================================

// Used by both Block/Create and Block/Edit
public class BlockVM
{
    [Required(ErrorMessage = "Block ID is required.")]
    [RegularExpression(@"^[A-Za-z]{1,2}$", ErrorMessage = "Block ID must be 1 or 2 letters, e.g. A.")]
    [Remote("CheckId", "Block", ErrorMessage = "This Block ID already exists.")]   // AJAX check while typing
    [DisplayName("Block ID")]
    public string Id { get; set; } = "";

    [Required(ErrorMessage = "Block name is required.")]
    [StringLength(50, ErrorMessage = "Block name can't be longer than 50 characters.")]
    [DisplayName("Block Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please choose Male or Female.")]
    [RegularExpression("^(M|F)$", ErrorMessage = "Please choose Male or Female.")]
    [DisplayName("For")]
    public string Gender { get; set; } = "";
}

// Used by both Unit/Create and Unit/Edit.
// The unit ID is built from these 3 fields: Block "A", floor 3, unit 1 -> "A-03-01"
public class UnitVM
{
    // Empty when adding; holds the current ID when editing
    public string? OldId { get; set; }

    [Required(ErrorMessage = "Please choose a block.")]
    [DisplayName("Block")]
    public string BlockId { get; set; } = "";

    [Required(ErrorMessage = "Floor is required.")]
    [Range(1, 50, ErrorMessage = "Floor must be between 1 and 50.")]
    public int? Floor { get; set; }

    [Required(ErrorMessage = "Unit No is required.")]
    [Range(1, 99, ErrorMessage = "Unit No must be between 1 and 99.")]
    [Remote("CheckUnit", "Unit", AdditionalFields = "BlockId,Floor,OldId",
            ErrorMessage = "This unit already exists.")]   // AJAX check while typing
    [DisplayName("Unit No")]
    public int? UnitNo { get; set; }
}

// Used by both Room/Create and Room/Edit.
// The room ID is the unit ID + room letter: "A-03-01" + "A" -> "A-03-01-A"
public class RoomVM
{
    [Required(ErrorMessage = "Please choose a unit.")]
    [DisplayName("Unit")]
    public string UnitId { get; set; } = "";

    [Required(ErrorMessage = "Room No is required.")]
    [RegularExpression("^[A-Za-z]$", ErrorMessage = "Room No must be one letter, e.g. A.")]
    [Remote("CheckRoom", "Room", AdditionalFields = "UnitId",
            ErrorMessage = "This room already exists.")]   // AJAX check while typing
    [DisplayName("Room No")]
    public string RoomNo { get; set; } = "";

    [Required(ErrorMessage = "Please choose a room size.")]
    [RegularExpression("^(Single|Double)$", ErrorMessage = "Please choose Single or Double.")]
    [DisplayName("Room Size")]
    public string Size { get; set; } = "Single";

    [Required(ErrorMessage = "Monthly rent is required.")]
    [Range(50, 5000, ErrorMessage = "Rent must be between RM 50 and RM 5,000.")]
    [DisplayName("Monthly Rent per Bed (RM)")]
    public decimal? Rent { get; set; }

    [Required(ErrorMessage = "Please choose a status.")]
    [RegularExpression("^(Available|Maintenance)$", ErrorMessage = "Please choose Available or Maintenance.")]
    public string Status { get; set; } = "Available";

    [DisplayName("Room Photo")]
    public IFormFile? Photo { get; set; }

    // Current photo file name, only used to show it on the Edit page
    public string? PhotoURL { get; set; }
}

// Room/Batch: the CSV upload form
public class RoomBatchVM
{
    [Required(ErrorMessage = "Please choose a CSV file.")]
    [DisplayName("CSV File")]
    public IFormFile? File { get; set; }
}

// One line of the uploaded CSV, after checking (shown in the preview table)
public class RoomCsvRow
{
    public int Line { get; set; }                  // line number in the file, for error messages

    // Values exactly as typed in the CSV
    public string BlockId { get; set; } = "";
    public string Floor { get; set; } = "";
    public string UnitNo { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public string Size { get; set; } = "";
    public string Rent { get; set; } = "";
    public string Status { get; set; } = "";

    // Worked out from the values above (only when they are valid)
    public string UnitId { get; set; } = "";       // e.g. "A-03-01"
    public string RoomId { get; set; } = "";       // e.g. "A-03-01-A"
    public bool NewUnit { get; set; }              // true = this unit doesn't exist yet and will be created
    public int FloorValue { get; set; }
    public int UnitNoValue { get; set; }
    public decimal RentValue { get; set; }

    public List<string> Errors { get; set; } = [];
    public bool IsValid => Errors.Count == 0;
}

// =====================================================================
// Room Application & Check-In / Check-Out ViewModels (PIC: Lai Zheng Xiang)
// =====================================================================

// One room card on the student's "Browse Rooms" page
public class RoomCardVM
{
    public string Id { get; set; } = "";
    public string BlockName { get; set; } = "";
    public int Floor { get; set; }
    public string UnitId { get; set; } = "";
    public string Size { get; set; } = "";
    public decimal Rent { get; set; }
    public string PhotoURL { get; set; } = "";
    public int Capacity { get; set; }      // Single = 1 bed, Double = 2 beds
    public int Taken { get; set; }         // beds used by approved / signed / checked-in applications
    public int BedsLeft => Capacity - Taken;
    public string Status { get; set; } = "Available";   // Available / Maintenance (used by the floor plan)
}

// One unit on the floor plan, with its rooms
public class FloorUnitVM
{
    public string UnitId { get; set; } = "";
    public List<RoomCardVM> Rooms { get; set; } = [];
}

// Student's room application form
public class ApplyVM
{
    public string RoomId { get; set; } = "";

    [Required(ErrorMessage = "Choose a start date.")]
    [DisplayName("Start Date")]
    public DateOnly? StartDate { get; set; }

    [Required(ErrorMessage = "Choose a contract length.")]
    [DisplayName("Contract Length")]
    public int? Months { get; set; }      // 6 or 12
}

// Admin rejects an application (or a renewal / swap)
public class RejectVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Enter a reason so the student knows why.")]
    [StringLength(200, ErrorMessage = "{0} can't be longer than {1} characters.")]
    public string? Reason { get; set; }
}

// Student e-signs the hostel agreement
public class SignVM
{
    public int Id { get; set; }

    public string? Signature { get; set; }   // PNG image from the signature box, as "data:image/png;base64,..."

    public bool Agree { get; set; }          // "I have read and agree" tick box
}

// Student requests a contract renewal
public class RenewVM
{
    [Required(ErrorMessage = "Choose how many months to extend.")]
    [DisplayName("Extend By")]
    public int? Months { get; set; }         // 6 or 12
}

// Student asks another resident to swap rooms
public class SwapVM
{
    [Required(ErrorMessage = "Enter the student ID of the person you want to swap with.")]
    [StringLength(20, ErrorMessage = "{0} can't be longer than {1} characters.")]
    [DisplayName("Their Student ID")]
    public string? StudentNo { get; set; }
}

// =====================================================================
// Facility Maintenance & Facility Booking ViewModels (PIC: Desmond Ong Li Heng)
// =====================================================================

public class FacilityVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "{0} is required.")]
    [StringLength(100, ErrorMessage = "{0} can't be longer than {1} characters.")]
    [Remote("CheckName", "Facility", AdditionalFields = nameof(Id), ErrorMessage = "A facility with this name already exists.")]
    [DisplayName("Facility Name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please choose a facility type.")]
    [DisplayName("Facility Type")]
    public string Type { get; set; } = FacilityTypes.Laundry;

    [Required(ErrorMessage = "Please choose a status.")]
    public string Status { get; set; } = FacilityStatus.Available;

    [StringLength(500, ErrorMessage = "{0} can't be longer than {1} characters.")]
    public string? Description { get; set; } = "";

    [DisplayName("Facility Photos")]
    public List<IFormFile>? Photos { get; set; }

    public List<FacilityPhoto> ExistingPhotos { get; set; } = [];
}

public class TimeSlotVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Please choose a facility.")]
    [Range(1, int.MaxValue, ErrorMessage = "Please choose a facility.")]
    [DisplayName("Facility")]
    public int FacilityId { get; set; }

    [Required(ErrorMessage = "Start time is required.")]
    [DisplayName("Start Time")]
    public TimeOnly StartTime { get; set; } = new(8, 0);

    [Required(ErrorMessage = "End time is required.")]
    [DisplayName("End Time")]
    public TimeOnly EndTime { get; set; } = new(8, 45);
}

public class TimeSlotBatchVM
{
    [Required(ErrorMessage = "Please choose a facility.")]
    [Range(1, int.MaxValue, ErrorMessage = "Please choose a facility.")]
    [DisplayName("Facility")]
    public int FacilityId { get; set; }

    [Required]
    [DisplayName("First Slot Starts")]
    public TimeOnly FirstStart { get; set; } = new(8, 0);

    [Required]
    [DisplayName("Last Slot Ends By")]
    public TimeOnly LastEnd { get; set; } = new(22, 0);

    [Required]
    [Range(15, 240, ErrorMessage = "Duration must be between 15 and 240 minutes.")]
    [DisplayName("Slot Duration (minutes)")]
    public int DurationMinutes { get; set; } = 45;

    [Range(0, 60, ErrorMessage = "Gap must be between 0 and 60 minutes.")]
    [DisplayName("Break Between Slots (minutes)")]
    public int BreakMinutes { get; set; } = 15;
}

public class FacilitySlotStatusVM
{
    public int TimeSlotId { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool IsBooked { get; set; }
    public bool BookedByMe { get; set; }
    public int? MyBookingId { get; set; }
    public bool IsPast { get; set; }
    public bool OverlapsMyOtherBooking { get; set; }
}

public class BookSlotVM
{
    public int FacilityId { get; set; }
    public int TimeSlotId { get; set; }
    public DateOnly BookingDate { get; set; }
}

public class QrCheckInVM
{
    [Required(ErrorMessage = "Please scan the student's booking pass or enter its code.")]
    [DisplayName("Booking Pass Code")]
    public string Code { get; set; } = "";
}
