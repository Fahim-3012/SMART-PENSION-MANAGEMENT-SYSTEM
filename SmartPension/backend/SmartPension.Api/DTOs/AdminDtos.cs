using System.ComponentModel.DataAnnotations;
using SmartPension.Api.Models;

namespace SmartPension.Api.DTOs;

public record NameCount(string Name, int Count, decimal Amount);

public record AdminDashboardDto(
    int TotalCustomers, int NewCustomersThisMonth, int ActivePolicies, int PendingApplications, int ApprovedPolicies,
    int RejectedPolicies, decimal TotalPremiumCollected, decimal PremiumThisMonth, int PendingPremiumCount,
    decimal PendingPremiumAmount, int OverduePremiumCount, int TotalClaims, int PendingClaims, int ApprovedClaims,
    int RejectedClaims, decimal ClaimsPaidAmount, int PendingClaimPayouts, int PendingBankVerifications, int PendingKyc,
    int PendingNominees, int OpenComplaints, int ActiveAgents, int ActiveOfficers, decimal PendingCommission,
    IReadOnlyList<NameCount> PoliciesByType, IReadOnlyList<NameCount> PoliciesByStatus, IReadOnlyList<NameCount> ClaimsByStatus,
    IReadOnlyList<ChartPoint> Chart, IReadOnlyList<PolicySummaryDto> RecentApplications, IReadOnlyList<ClaimSummaryDto> RecentClaims);

// ---------------- Customers (admin) ----------------
public record AdminCustomerItem(
    int Id, string? CustomerCode, string FullName, string Email, string Phone, string NidMasked, AccountStatus Status,
    VerificationStatus KycStatus, bool IsActive, int? AgentId, string? AgentName, int PolicyCount, int ActivePolicyCount,
    DateTime CreatedAt);

public record AdminCustomerDetailDto(
    CustomerProfileDto Profile, bool IsActive, DateTime? LastLoginAt, IReadOnlyList<PolicySummaryDto> Policies,
    IReadOnlyList<ClaimSummaryDto> Claims, IReadOnlyList<BankAccountDto> BankAccounts, IReadOnlyList<NomineeDto> Nominees,
    IReadOnlyList<PremiumDto> RecentPremiums, decimal PremiumsPaid, decimal ClaimsPaid, int Complaints,
    IReadOnlyList<LoginHistoryItem> LoginHistory, string UserId);

public class AdminUpdateCustomerRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [MaxLength(150)] public string? FullNameBn { get; set; }
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(300, MinimumLength = 5)] public string Address { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Occupation { get; set; } = string.Empty;
    [Range(0, 100_000_000)] public decimal? MonthlyIncome { get; set; }
    [Required] public DateTime? DateOfBirth { get; set; }
    [Required] public Gender? Gender { get; set; }
}

/// <summary>An agent registers a customer: the account is created and the customer sets a password from an email link.</summary>
public class StaffCreateCustomerRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\d{10}|\d{13}|\d{17})$", ErrorMessage = "NID must be 10, 13 or 17 digits.")]
    public string NidNumber { get; set; } = string.Empty;
    [Required] public DateTime? DateOfBirth { get; set; }
    [Required] public Gender? Gender { get; set; }
    [Required, StringLength(300, MinimumLength = 5)] public string Address { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Occupation { get; set; } = string.Empty;
    [Range(0, 100_000_000)] public decimal? MonthlyIncome { get; set; }
}

public class AgentUpdateCustomerRequest
{
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(300, MinimumLength = 5)] public string Address { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Occupation { get; set; } = string.Empty;
    [Range(0, 100_000_000)] public decimal? MonthlyIncome { get; set; }
}

// ---------------- Agents ----------------
public record AgentDto(
    int Id, string? AgentCode, string UserId, string FullName, string Email, string Phone, string Region, string? LicenseNumber,
    decimal CommissionRatePercent, AccountStatus Status, bool IsActive, DateTime JoinedAt, int CustomerCount, int PolicyCount,
    int ActivePolicyCount, decimal PremiumCollected, decimal CommissionEarned, decimal CommissionPending);

public class CreateAgentRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Region { get; set; } = string.Empty;
    [MaxLength(50)] public string? LicenseNumber { get; set; }
    [Range(0, 40)] public decimal CommissionRatePercent { get; set; } = 5;
    [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = string.Empty;
}

public class UpdateAgentRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Region { get; set; } = string.Empty;
    [MaxLength(50)] public string? LicenseNumber { get; set; }
    [Range(0, 40)] public decimal CommissionRatePercent { get; set; }
}

public record CommissionDto(
    int Id, int AgentId, string AgentName, string? AgentCode, int PolicyId, string? PolicyNumber, string CustomerName,
    int? InstallmentNumber, decimal PremiumAmount, decimal RatePercent, decimal Amount, CommissionStatus Status,
    string? PayoutReference, DateTime CreatedAt, DateTime? PaidAt);

public record AgentChartPoint(string Label, int Year, int Month, decimal Premiums, decimal Commission, int PoliciesSold);

public record AgentDashboardDto(
    AgentDto Agent, int PendingApplications, decimal PremiumThisMonth, decimal CommissionThisMonth, decimal CommissionPaid,
    int PoliciesSoldThisMonth, IReadOnlyList<AgentChartPoint> Chart, IReadOnlyList<PolicySummaryDto> RecentPolicies,
    IReadOnlyList<PolicySummaryDto> UpcomingRenewals, IReadOnlyList<PremiumDto> OverduePremiums);

// ---------------- Claim officers ----------------
public record ClaimOfficerDto(
    int Id, string? OfficerCode, string UserId, string FullName, string Email, string Phone, string Department,
    decimal ApprovalLimit, AccountStatus Status, bool IsActive, DateTime JoinedAt, int OpenClaims, int DecidedClaims);

public class CreateOfficerRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Department { get; set; } = "Claims";
    [Range(0, 1_000_000_000)] public decimal ApprovalLimit { get; set; } = 50000;
    [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = string.Empty;
}

public class UpdateOfficerRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Department { get; set; } = "Claims";
    [Range(0, 1_000_000_000)] public decimal ApprovalLimit { get; set; }
}

public record OfficerDashboardDto(
    ClaimOfficerDto Officer, int Unassigned, int MyOpen, int MyRecommended, int DecidedThisMonth, decimal ApprovedThisMonth,
    IReadOnlyList<NameCount> StatusCounts, IReadOnlyList<ClaimSummaryDto> Queue);

// ---------------- Reports ----------------
public record ReportColumn(string Key, string Label, string Kind);
public record ReportTotal(string Label, decimal Value, string Kind);
public record ReportBar(string Label, decimal Value, decimal Value2);

public record ReportResult(
    string Type, string Title, DateTime From, DateTime To, IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<Dictionary<string, object?>> Rows, IReadOnlyList<ReportTotal> Totals, IReadOnlyList<ReportBar> Chart,
    string? ChartLabel, string? ChartLabel2, bool Truncated);

// ---------------- Audit, settings, admin users ----------------
public record AuditLogDto(long Id, string? UserEmail, string? UserRole, string Action, string EntityType, string? EntityId,
    string? Details, string? IpAddress, DateTime CreatedAt);

public record SettingDto(string Key, string Value, string? Description, string Group, DateTime UpdatedAt);

public class UpdateSettingsRequest
{
    [Required] public Dictionary<string, string?> Values { get; set; } = new();
}

public record AdminUserDto(string Id, string Email, string FullName, IList<string> Roles, bool IsActive, DateTime CreatedAt,
    DateTime? LastLoginAt);

public class CreateAdminRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = string.Empty;
    [Required, RegularExpression("^(Admin|SuperAdmin)$")] public string Role { get; set; } = Roles.Admin;
}

public class ChangeRoleRequest
{
    [Required, RegularExpression("^(Admin|SuperAdmin)$")] public string Role { get; set; } = Roles.Admin;
}
