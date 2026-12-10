using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace StudentHostelSystem.Models;

// =========================================================================
// Account / Auth Stub ViewModel (Practical 07)
// =========================================================================
public class GenerateBillsVM
{
    [Required]
    [DisplayName("Billing Month")]
    [RegularExpression(@"^\d{4}-\d{2}$", ErrorMessage = "Billing Month must be in YYYY-MM format.")]
    public string BillingMonth { get; set; } = DateTime.Today.ToString("yyyy-MM");

    [Required]
    [DataType(DataType.Date)]
    [DisplayName("Due Date")]
    public DateOnly DueDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(10));
}

public class PayBillVM
{
    public Bill Bill { get; set; } = null!;
    public decimal TotalDue => Bill.Amount + Bill.LateFine;
    public bool IsPayPalConfigured { get; set; }
    public string PayPalClientId { get; set; } = "";
    public string Currency { get; set; } = "MYR";
}

public class RevenueReportVM
{
    public int SelectedYear { get; set; }
    public List<int> AvailableYears { get; set; } = [];
    public decimal TotalCollected { get; set; }
    public decimal TotalRentCollected { get; set; }
    public decimal TotalLateFineCollected { get; set; }
    public decimal TotalPending { get; set; }
    public decimal TotalOverdue { get; set; }
    public int PaidCount { get; set; }
    public int UnpaidCount { get; set; }
    public int OverdueCount { get; set; }

    public List<string> MonthLabels { get; set; } = [];
    public List<decimal> MonthlyRentData { get; set; } = [];
    public List<decimal> MonthlyFineData { get; set; } = [];

    public List<string> BlockLabels { get; set; } = [];
    public List<decimal> BlockRevenueData { get; set; } = [];
}

// =========================================================================
// Nelson Henry - Module 7: Visitor Management ViewModels
// =========================================================================
public class VisitRequestFormVM
{
    public int? Id { get; set; }

    [Required]
    [DataType(DataType.Date)]
    [DisplayName("Visit Date")]
    public DateOnly VisitDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(1));

    [Required]
    [DataType(DataType.Time)]
    [DisplayName("Arrival Time")]
    public TimeOnly ArrivalTime { get; set; } = new TimeOnly(10, 0);

    [Required]
    [StringLength(20)]
    [RegularExpression(@"^[0-9+\-\s]{7,20}$", ErrorMessage = "Please enter a valid contact phone number (7-20 digits).")]
    [DisplayName("Contact Phone")]
    public string ContactPhone { get; set; } = "";

    [Required(ErrorMessage = "At least one visitor is required.")]
    public List<string> VisitorNames { get; set; } = [""];

    // Display helpers for visiting hours & daily quota
    public TimeOnly VisitingStart { get; set; }
    public TimeOnly VisitingEnd { get; set; }
    public int MaxVisitorsPerDay { get; set; }
}

public class ScanQrVM
{
    [Required(ErrorMessage = "Please scan or enter a QR Pass Token.")]
    [StringLength(64)]
    [DisplayName("QR Pass Token")]
    public string QRToken { get; set; } = "";

    public VisitRequest? VerifiedRequest { get; set; }
    public string? ScanMessage { get; set; }
    public bool ScanSuccess { get; set; }
}
