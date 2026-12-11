namespace SmartPension.Api.Models;

public enum Gender { Male, Female, Other }

/// <summary>Account state of a customer, agent or claim officer profile.</summary>
public enum AccountStatus { Pending, Active, Suspended, Deactivated }

/// <summary>Generic review state (identity / KYC, bank accounts, nominees, face checks).</summary>
public enum VerificationStatus { NotSubmitted, Pending, Verified, Rejected }

public enum PaymentFrequency { Monthly, Quarterly, Yearly }

/// <summary>
/// Policy life cycle: Pending (application) → Approved (waiting for first premium) → Active → Expired.
/// Side exits: Rejected, Cancelled, Lapsed (premium overdue past the grace period; paying reinstates it).
/// </summary>
public enum PolicyStatus { Pending, Approved, Active, Lapsed, Expired, Cancelled, Rejected }

public enum PremiumStatus { Pending, Paid, Overdue, Cancelled }

public enum PaymentMethod { BKash, Nagad, Rocket, Card, BankTransfer, Cash }

/// <summary>
/// Claim life cycle: Submitted → UnderReview (an officer took it) → Recommended (officer verified it and sent it to an admin)
/// → Approved → Paid. Rejected can happen at officer (within limit) or admin level. Withdrawn = cancelled by the customer.
/// </summary>
public enum ClaimStatus { Submitted, UnderReview, Recommended, Approved, Rejected, Paid, Withdrawn }

public enum ClaimRecommendation { Approve, Reject }

public enum ClaimPaymentStatus { Pending, Paid, Failed }

public enum CommissionStatus { Pending, Paid, Cancelled }

public enum ComplaintStatus { Open, InProgress, Resolved, Closed }

public enum FaceCheckPurpose { Enrollment, Verification }

/// <summary>Pension account ledger entry: Credit = monthly pension paid in, Debit = money taken out by a withdrawal.</summary>
public enum PensionTxnType { Credit, Debit }

/// <summary>
/// Pension withdrawal life cycle: Pending (customer asked) → Approved (admin approved, balance debited) → Paid (money sent,
/// bank reference recorded). Side exits: Rejected by an admin, Cancelled by the customer while still Pending.
/// </summary>
public enum WithdrawalStatus { Pending, Approved, Paid, Rejected, Cancelled }

/// <summary>Pensioner registry: kind of pension (from the master list).</summary>
public enum PensionType { Government, Autonomous, Private, Military, OldAge }

public static class Roles
{
    public const string Customer = "Customer";
    public const string Agent = "Agent";
    public const string ClaimOfficer = "ClaimOfficer";
    public const string Admin = "Admin";
    public const string SuperAdmin = "SuperAdmin";
    public static readonly string[] All = { Customer, Agent, ClaimOfficer, Admin, SuperAdmin };
}

public static class Policies
{
    public const string AdminOnly = "AdminOnly";
    public const string SuperAdminOnly = "SuperAdminOnly";
    public const string CustomerOnly = "CustomerOnly";
    public const string AgentOnly = "AgentOnly";
    public const string ClaimOfficerOnly = "ClaimOfficerOnly";
    /// <summary>Claim officers and admins (claim review screens).</summary>
    public const string ClaimStaff = "ClaimStaff";
    /// <summary>Any staff member (agent, officer, admin) — read-only policy lookups.</summary>
    public const string Staff = "Staff";
}

public static class SettingKeys
{
    public const string RequireEmailVerification = "RequireEmailVerification";
    public const string RequireKycForPolicy = "RequireKycForPolicy";
    public const string RequireKycForClaims = "RequireKycForClaims";
    public const string FaceMatchThreshold = "FaceMatchThreshold";
    public const string QuarterlyDiscountPercent = "QuarterlyDiscountPercent";
    public const string YearlyDiscountPercent = "YearlyDiscountPercent";
    public const string RenewalDiscountPercent = "RenewalDiscountPercent";
    public const string AgeLoadingPercentPerYear = "AgeLoadingPercentPerYear";
    public const string AgeLoadingStartAge = "AgeLoadingStartAge";
    public const string DefaultAgentCommissionPercent = "DefaultAgentCommissionPercent";
    public const string PremiumReminderDays = "PremiumReminderDays";
    public const string ExpiryReminderDays = "ExpiryReminderDays";
    public const string RenewalWindowDays = "RenewalWindowDays";
    public const string SupportPhone = "SupportPhone";
    public const string SupportEmail = "SupportEmail";
    public const string SupportHours = "SupportHours";
    public const string EmailNotificationsEnabled = "EmailNotificationsEnabled";
    public const string MinWithdrawalAmount = "MinWithdrawalAmount";
    public const string MaxWithdrawalAmount = "MaxWithdrawalAmount";
}
