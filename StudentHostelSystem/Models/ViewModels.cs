using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace StudentHostelSystem.Models;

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
    [Required, StringLength(100)]
    [DisplayName("Email or Student ID")]
    public string EmailOrStudentId { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 5), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DisplayName("Remember Me")]
    public bool RememberMe { get; set; }
}

public class RegisterVM
{
    [Required, StringLength(100), EmailAddress]
    [Remote("CheckEmail", "Account", ErrorMessage = "Email is already registered.")]
    public string Email { get; set; } = "";

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    [DataType(DataType.Password)]
    [DisplayName("Confirm Password")]
    public string Confirm { get; set; } = "";

    [DisplayName("Profile Photo (optional)")]
    public IFormFile? Photo { get; set; }
}

public class GoogleRegisterVM
{
    [Required, StringLength(100), EmailAddress]
    public string Email { get; set; } = "";

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";
}

public class UpdatePasswordVM
{
    public bool HasPassword { get; set; } = true;

    [StringLength(100, MinimumLength = 5), DataType(DataType.Password)]
    [DisplayName("Current Password")]
    public string? Current { get; set; }

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    [DisplayName("New Password")]
    public string New { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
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

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string? Gender { get; set; }

    public string? PhotoURL { get; set; }

    [DisplayName("Change Photo")]
    public IFormFile? Photo { get; set; }
}

public class ResetPasswordVM
{
    [Required, StringLength(100), EmailAddress]
    public string Email { get; set; } = "";
}

public class ResetPasswordConfirmVM
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Token { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    [DisplayName("New Password")]
    public string NewPassword { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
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
    [Required, StringLength(100), EmailAddress]
    [Remote("CheckEmail", "Account", ErrorMessage = "Email is already registered.")]
    public string Email { get; set; } = "";

    [StringLength(20)]
    [DisplayName("Student ID (auto-generated if blank)")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Student ID must be 5-20 letters/digits.")]
    [Remote("CheckStudentId", "Account", ErrorMessage = "Student ID is already registered.")]
    public string? StudentId { get; set; }

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

    [DisplayName("Profile Photo (optional)")]
    public IFormFile? Photo { get; set; }
}

public class StudentEditVM
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, StringLength(20)]
    [DisplayName("Student ID")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Student ID must be 5-20 letters/digits.")]
    [Remote("CheckStudentId", "Account", AdditionalFields = nameof(Email), ErrorMessage = "Student ID is already registered.")]
    public string StudentId { get; set; } = "";

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, RegularExpression(@"^(M|F)$", ErrorMessage = "Please select Male or Female.")]
    public string Gender { get; set; } = "M";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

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
    [Required, StringLength(100), EmailAddress]
    [Remote("CheckEmail", "Account", ErrorMessage = "Email is already registered.")]
    public string Email { get; set; } = "";

    [StringLength(20)]
    [DisplayName("Admin / Staff ID (auto-generated if blank)")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Staff ID must be 5-20 letters/digits.")]
    [Remote("CheckStaffId", "Account", ErrorMessage = "Staff ID is already registered.")]
    public string? StaffId { get; set; }

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = PasswordRules.ErrorMessage)]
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
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, StringLength(20)]
    [DisplayName("Admin / Staff ID")]
    [RegularExpression(@"^[A-Za-z0-9\-]{5,20}$", ErrorMessage = "Staff ID must be 5-20 letters/digits.")]
    [Remote("CheckStaffId", "Account", AdditionalFields = nameof(Email), ErrorMessage = "Staff ID is already registered.")]
    public string StaffId { get; set; } = "";

    [Required, StringLength(100)]
    [DisplayName("Full Name")]
    public string Name { get; set; } = "";

    [Required, StringLength(5)]
    [DisplayName("Country")]
    public string PhoneCountry { get; set; } = "MY";

    [Required, StringLength(18)]
    [CountryPhone]
    [DisplayName("Phone Number")]
    public string PhoneNumber { get; set; } = "";

    [DisplayName("Active Account")]
    public bool IsActive { get; set; } = true;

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

    [Required, StringLength(120)]
    public string Title { get; set; } = "";

    [Required, StringLength(2000)]
    public string Content { get; set; } = "";

    [Required, StringLength(30)]
    public string Category { get; set; } = "General";

    [DisplayName("Published")]
    public bool IsPublished { get; set; } = true;

    [Required, DataType(DataType.DateTime)]
    [DisplayName("Publish Date & Time")]
    public DateTime PublishedAt { get; set; } = DateTime.Now;

    [DataType(DataType.DateTime)]
    [DisplayName("Expiry Date & Time (optional)")]
    public DateTime? ExpiresAt { get; set; }
}
