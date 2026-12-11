using System.ComponentModel.DataAnnotations;
using SmartPension.Api.Models;

namespace SmartPension.Api.DTOs;

// ---------------- Insurance types & plans ----------------
public record InsuranceTypeDto(
    int Id, string Code, string Name, string? NameBn, string Description, string? DescriptionBn, string Icon,
    string? InsuredItemLabel, IReadOnlyList<string> ClaimCategories, bool IsActive, int SortOrder, int PlanCount);

public class InsuranceTypeRequest
{
    [Required, RegularExpression("^[A-Z][A-Z0-9]{1,19}$", ErrorMessage = "Code: 2–20 capital letters or digits, e.g. LIFE.")]
    public string Code { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
    [MaxLength(100)] public string? NameBn { get; set; }
    [Required, StringLength(1000, MinimumLength = 5)] public string Description { get; set; } = string.Empty;
    [MaxLength(1000)] public string? DescriptionBn { get; set; }
    [MaxLength(40)] public string Icon { get; set; } = "Shield";
    [MaxLength(100)] public string? InsuredItemLabel { get; set; }
    [Required, StringLength(300, MinimumLength = 3)] public string ClaimCategories { get; set; } = "General";
    public bool IsActive { get; set; } = true;
    [Range(0, 1000)] public int SortOrder { get; set; }
}

public record InsurancePlanDto(
    int Id, int InsuranceTypeId, string TypeCode, string TypeName, string? TypeNameBn, string TypeIcon, string? InsuredItemLabel,
    string Code, string Name, string? NameBn, string Description, string CoverageDetails, string Exclusions, string Terms,
    string Eligibility, decimal MinCoverage, decimal MaxCoverage, decimal BaseRatePercent, decimal MinAnnualPremium,
    int DurationMonths, int MinAge, int MaxAge, bool AgeRated, int WaitingPeriodDays, int GracePeriodDays,
    decimal LateFeePercent, decimal Deductible, decimal ClaimCoveragePercent, IReadOnlyList<string> AllowedFrequencies,
    bool RequiresNominee, bool IsActive, int PolicyCount);

public class InsurancePlanRequest : IValidatableObject
{
    [Range(1, int.MaxValue)] public int InsuranceTypeId { get; set; }
    [Required, RegularExpression("^[A-Z0-9-]{3,30}$", ErrorMessage = "Code: 3–30 capital letters, digits or dashes.")]
    public string Code { get; set; } = string.Empty;
    [Required, StringLength(120, MinimumLength = 3)] public string Name { get; set; } = string.Empty;
    [MaxLength(120)] public string? NameBn { get; set; }
    [Required, StringLength(1000, MinimumLength = 5)] public string Description { get; set; } = string.Empty;
    [Required, StringLength(2000, MinimumLength = 3)] public string CoverageDetails { get; set; } = string.Empty;
    [MaxLength(2000)] public string Exclusions { get; set; } = string.Empty;
    [MaxLength(3000)] public string Terms { get; set; } = string.Empty;
    [MaxLength(1000)] public string Eligibility { get; set; } = string.Empty;
    [Range(1000, 1_000_000_000)] public decimal MinCoverage { get; set; }
    [Range(1000, 1_000_000_000)] public decimal MaxCoverage { get; set; }
    [Range(0.001, 100)] public decimal BaseRatePercent { get; set; }
    [Range(0, 100_000_000)] public decimal MinAnnualPremium { get; set; }
    [Range(1, 600)] public int DurationMonths { get; set; } = 12;
    [Range(0, 100)] public int MinAge { get; set; } = 18;
    [Range(0, 100)] public int MaxAge { get; set; } = 65;
    public bool AgeRated { get; set; }
    [Range(0, 730)] public int WaitingPeriodDays { get; set; }
    [Range(0, 180)] public int GracePeriodDays { get; set; } = 30;
    [Range(0, 50)] public decimal LateFeePercent { get; set; } = 2;
    [Range(0, 100_000_000)] public decimal Deductible { get; set; }
    [Range(1, 100)] public decimal ClaimCoveragePercent { get; set; } = 100;
    [MinLength(1, ErrorMessage = "Choose at least one payment frequency.")]
    public List<PaymentFrequency> AllowedFrequencies { get; set; } = new();
    public bool RequiresNominee { get; set; }
    public bool IsActive { get; set; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MaxCoverage < MinCoverage)
            yield return new ValidationResult("Maximum coverage must be at least the minimum coverage.", new[] { nameof(MaxCoverage) });
        if (MaxAge < MinAge)
            yield return new ValidationResult("Maximum age must be at least the minimum age.", new[] { nameof(MaxAge) });
    }
}

public class QuoteRequest
{
    [Range(1, int.MaxValue)] public int PlanId { get; set; }
    [Range(1, 1_000_000_000)] public decimal CoverageAmount { get; set; }
    [Required] public PaymentFrequency? PaymentFrequency { get; set; }
    /// <summary>Used for visitors; signed-in customers are quoted with their own date of birth.</summary>
    public DateTime? DateOfBirth { get; set; }
}

public record PremiumQuote(
    int PlanId, string PlanName, decimal CoverageAmount, PaymentFrequency Frequency, int Age, decimal BaseAnnualPremium,
    decimal AgeLoadingPercent, decimal DiscountPercent, decimal AnnualPremium, decimal InstallmentAmount,
    int TotalInstallments, int MonthsPerInstallment, decimal TotalPremium, int DurationMonths);

// ---------------- Policies ----------------
public class ApplyPolicyRequest
{
    [Range(1, int.MaxValue)] public int PlanId { get; set; }
    [Range(1, 1_000_000_000)] public decimal CoverageAmount { get; set; }
    public PaymentFrequency PaymentFrequency { get; set; }
    [MaxLength(200)] public string? InsuredItem { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
    [Range(typeof(bool), "true", "true", ErrorMessage = "Please accept the plan terms and exclusions.")]
    public bool AcceptedTerms { get; set; }
}

public class AgentApplyPolicyRequest : ApplyPolicyRequest
{
    [Range(1, int.MaxValue)] public int CustomerId { get; set; }
}

public class ApprovePolicyRequest
{
    public DateTime? StartDate { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
}

public class AssignAgentRequest
{
    public int? AgentId { get; set; }
}

public record PolicySummaryDto(
    int Id, string? PolicyNumber, int CustomerId, string CustomerName, string? CustomerCode, int PlanId, string PlanName,
    string? PlanNameBn, string TypeCode, string TypeName, string? TypeNameBn, string TypeIcon, decimal CoverageAmount,
    PaymentFrequency PaymentFrequency, decimal InstallmentAmount, decimal AnnualPremium, PolicyStatus Status,
    DateTime? StartDate, DateTime? EndDate, DateTime AppliedAt, int? AgentId, string? AgentName, bool IsRenewed,
    int? RenewedFromPolicyId);

public record DocumentDto(int Id, string DocumentType, string FileName, string ContentType, long SizeBytes, DateTime UploadedAt);

public record PolicyStatsDto(
    decimal PaidTotal, decimal OutstandingTotal, int PaidCount, int InstallmentCount, decimal ClaimedTotal,
    decimal RemainingCoverage, DateTime? NextDueDate, decimal? NextDueAmount);

public record PolicyActionsDto(bool CanRenew, bool CanCancel, bool CanClaim, bool CanPay, bool CanUpload);

public record PolicyDetailDto(
    PolicySummaryDto Policy, InsurancePlanDto Plan, decimal DiscountPercent, int DurationMonths, string? InsuredItem,
    string? ApplicationNote, string? StatusReason, DateTime? ReviewedAt, DateTime? ActivatedAt, DateTime? CancelledAt,
    string? RenewedFromNumber, int? RenewedToPolicyId, string? RenewedToNumber,
    IReadOnlyList<PremiumDto> Premiums, IReadOnlyList<DocumentDto> Documents, IReadOnlyList<ClaimSummaryDto> Claims,
    PolicyStatsDto Stats, PolicyActionsDto Actions, CustomerBriefDto Customer);

public record CustomerBriefDto(int Id, string? CustomerCode, string FullName, string Phone, string Email, string NidMasked,
    DateTime DateOfBirth, VerificationStatus KycStatus, AccountStatus Status);

// ---------------- Premiums ----------------
public record PremiumDto(
    int Id, int PolicyId, string? PolicyNumber, string PlanName, int InstallmentNumber, DateTime DueDate, decimal Amount,
    decimal LateFee, decimal AmountDue, decimal AmountPaid, PremiumStatus Status, string? InvoiceNumber, string? ReceiptNumber,
    PaymentMethod? Method, string? TransactionId, DateTime? PaidAt, string? Note, int CustomerId, string? CustomerName,
    string? CustomerCode);

public class PayPremiumRequest
{
    [Required] public PaymentMethod? Method { get; set; }
    /// <summary>Wallet number or card number (sandbox only; never stored).</summary>
    [Required, StringLength(25, MinimumLength = 6)] public string Account { get; set; } = string.Empty;
}

public class RecordPaymentRequest
{
    [Required] public PaymentMethod? Method { get; set; }
    [MaxLength(60)] public string? TransactionId { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
}

public record PaymentResultDto(string Message, PremiumDto Premium, PolicyStatus PolicyStatus);

// ---------------- Claims ----------------
public class SubmitClaimRequest
{
    [Range(1, int.MaxValue)] public int PolicyId { get; set; }
    [Required, StringLength(60, MinimumLength = 2)] public string Category { get; set; } = string.Empty;
    [Required] public DateTime? IncidentDate { get; set; }
    [Range(1, 1_000_000_000)] public decimal ClaimAmount { get; set; }
    [Required, StringLength(2000, MinimumLength = 20, ErrorMessage = "Describe what happened in at least 20 characters.")]
    public string Description { get; set; } = string.Empty;
    [Range(1, int.MaxValue, ErrorMessage = "Choose a bank account for the payout.")] public int BankAccountId { get; set; }
}

public record ClaimSummaryDto(
    int Id, string? ClaimNumber, int PolicyId, string? PolicyNumber, string PlanName, string TypeCode, int CustomerId,
    string CustomerName, string? CustomerCode, string Category, DateTime IncidentDate, decimal ClaimAmount,
    decimal? RecommendedAmount, decimal? ApprovedAmount, ClaimStatus Status, int? AssignedOfficerId, string? AssignedOfficerName,
    DateTime SubmittedAt, DateTime? DecidedAt);

public record ClaimCalculationDto(decimal ClaimAmount, decimal RemainingCoverage, decimal EligibleAmount,
    decimal CoveragePercent, decimal CoveredAmount, decimal Deductible, decimal Payable);

public record ClaimPaymentDto(
    int Id, int ClaimId, string? ClaimNumber, string? CustomerName, string? CustomerCode, decimal Amount, ClaimPaymentStatus Status,
    string? Reference, string? FailureReason, string BankName, string AccountNumber, DateTime CreatedAt, DateTime? PaidAt);

public record ClaimDetailDto(
    ClaimSummaryDto Claim, string Description, BankAccountDto? BankAccount, bool CustomerVerified, bool PolicyVerified,
    bool DocumentsVerified, string? OfficerNotes, ClaimRecommendation? Recommendation, DateTime? ReviewStartedAt,
    DateTime? RecommendedAt, string? DecisionReason, string? DecidedByRole, DateTime? PaidAt,
    IReadOnlyList<DocumentDto> Documents, ClaimPaymentDto? Payment, ClaimCalculationDto? Calculation,
    PolicySummaryDto Policy, CustomerBriefDto Customer, decimal? OfficerApprovalLimit, bool CanDecide);

public class ClaimReviewRequest
{
    public bool CustomerVerified { get; set; }
    public bool PolicyVerified { get; set; }
    public bool DocumentsVerified { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
}

public class ClaimRecommendRequest
{
    [Required] public ClaimRecommendation? Recommendation { get; set; }
    [Range(0, 1_000_000_000)] public decimal? Amount { get; set; }
    [Required, StringLength(2000, MinimumLength = 5)] public string Notes { get; set; } = string.Empty;
}

public class ClaimDecisionRequest
{
    public bool Approve { get; set; }
    [Range(0, 1_000_000_000)] public decimal? Amount { get; set; }
    [MaxLength(1000)] public string? Reason { get; set; }
}

public class AssignClaimRequest
{
    [Range(1, int.MaxValue)] public int OfficerId { get; set; }
}

public class ReferenceRequest
{
    [Required, StringLength(60, MinimumLength = 4)] public string Reference { get; set; } = string.Empty;
}

// ---------------- Bank accounts ----------------
public class BankAccountInput
{
    [Required, StringLength(120, MinimumLength = 2)] public string BankName { get; set; } = string.Empty;
    [Required, StringLength(120, MinimumLength = 2)] public string BranchName { get; set; } = string.Empty;
    [Required, StringLength(150, MinimumLength = 2)] public string AccountHolderName { get; set; } = string.Empty;
    [Required, RegularExpression(@"^\d{8,20}$", ErrorMessage = "Account number must be 8–20 digits.")]
    public string AccountNumber { get; set; } = string.Empty;
    [Required, RegularExpression(@"^\d{9}$", ErrorMessage = "Routing number must be 9 digits.")]
    public string RoutingNumber { get; set; } = string.Empty;
}

public record BankAccountDto(
    int Id, string BankName, string BranchName, string AccountHolderName, string AccountNumber, string? RoutingNumber,
    bool IsPrimary, VerificationStatus Status, string? RejectionReason, DateTime? VerifiedAt, DateTime CreatedAt, DateTime UpdatedAt);

public record BankVerificationDto(int Id, int BankAccountId, string Action, VerificationStatus StatusAfter, string? Note,
    string? ActorName, DateTime CreatedAt);

public record AdminBankAccountItem(
    int Id, int CustomerId, string CustomerName, string? CustomerCode, string BankName, string BranchName, string AccountHolderName,
    string AccountNumber, string? RoutingNumber, bool IsPrimary, VerificationStatus Status, string? RejectionReason,
    DateTime CreatedAt, DateTime UpdatedAt);

// ---------------- Nominees ----------------
public class NomineeRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [Required, StringLength(50, MinimumLength = 2)] public string Relationship { get; set; } = string.Empty;
    [RegularExpression(@"^(\d{10}|\d{13}|\d{17})$", ErrorMessage = "NID must be 10, 13 or 17 digits.")]
    public string? NidNumber { get; set; }
    [RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string? Phone { get; set; }
    public DateTime? DateOfBirth { get; set; }
    [Range(0.01, 100)] public decimal SharePercentage { get; set; }
}

public record NomineeDto(
    int Id, string FullName, string Relationship, string? NidNumber, string? Phone, DateTime? DateOfBirth, decimal SharePercentage,
    bool HasDocument, string? DocumentName, VerificationStatus Status, string? ReviewNote, bool IsDeleted, DateTime? DeletedAt,
    DateTime CreatedAt, DateTime UpdatedAt);

public record AdminNomineeItem(
    int Id, int CustomerId, string CustomerName, string? CustomerCode, string FullName, string Relationship, string? NidNumber,
    string? Phone, DateTime? DateOfBirth, decimal SharePercentage, bool HasDocument, VerificationStatus Status, string? ReviewNote,
    bool IsDeleted, DateTime CreatedAt, DateTime UpdatedAt);

// ---------------- Customer self-service ----------------
public record CustomerProfileDto(
    int Id, string? CustomerCode, string FullName, string? FullNameBn, string Email, bool EmailConfirmed, string NidNumber,
    DateTime DateOfBirth, int Age, Gender Gender, string Phone, string Address, string Occupation, decimal? MonthlyIncome,
    AccountStatus Status, string? StatusReason, VerificationStatus KycStatus, string? KycNote, DateTime? KycSubmittedAt,
    DateTime? KycReviewedAt, bool HasNidFront, bool HasNidBack, bool FaceEnrolled, DateTime? FaceEnrolledAt,
    int? AgentId, string? AgentName, string? AgentPhone, string? AgentCode, DateTime CreatedAt);

public class UpdateCustomerProfileRequest
{
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, StringLength(300, MinimumLength = 5)] public string Address { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Occupation { get; set; } = string.Empty;
    [Range(0, 100_000_000)] public decimal? MonthlyIncome { get; set; }
    [MaxLength(150)] public string? FullNameBn { get; set; }
}

public record ChartPoint(string Label, int Year, int Month, decimal Premiums, decimal Claims);

public record CustomerDashboardDto(
    CustomerProfileDto Profile, int ActivePolicies, decimal TotalCoverage, int PendingApplications, PremiumDto? NextPremium,
    int OverdueCount, decimal OverdueAmount, int OpenClaims, decimal ClaimsPaidTotal, decimal PremiumsPaidThisYear,
    int UnreadNotifications, int NomineeCount, string BankState, IReadOnlyList<PolicySummaryDto> Policies,
    IReadOnlyList<PremiumDto> UpcomingPremiums, IReadOnlyList<ClaimSummaryDto> RecentClaims, IReadOnlyList<ChartPoint> Chart);

// ---------------- Identity (KYC) & face ----------------
public record FaceVerificationDto(int Id, FaceCheckPurpose Purpose, VerificationStatus Status, string Method, double? MatchDistance,
    bool? LivenessPassed, string? RejectionReason, DateTime SubmittedAt, DateTime? ReviewedAt);

public record IdentityStatusDto(
    VerificationStatus KycStatus, string? KycNote, DateTime? KycSubmittedAt, DateTime? KycReviewedAt, bool HasNidFront,
    bool HasNidBack, bool FaceEnrolled, DateTime? FaceEnrolledAt, double Threshold, IReadOnlyList<FaceVerificationDto> History);

public class FaceVerifyForm
{
    [Required, MaxLength(6000)] public string Descriptor { get; set; } = string.Empty;
    [Required, MaxLength(100)] public string Challenge { get; set; } = string.Empty;
    public bool LivenessPassed { get; set; }
}

public record FaceResultDto(string Outcome, double? Distance, double Threshold, string Message, FaceVerificationDto Verification);

public record AdminKycItem(
    int CustomerId, string? CustomerCode, string FullName, string Email, string NidNumber, DateTime DateOfBirth, string Phone,
    VerificationStatus KycStatus, string? KycNote, DateTime? KycSubmittedAt, DateTime? KycReviewedAt, bool HasNidFront,
    bool HasNidBack, bool FaceEnrolled, int FaceChecks);

public record AdminFaceItem(
    int Id, int CustomerId, string CustomerName, string? CustomerCode, FaceCheckPurpose Purpose, VerificationStatus Status,
    string Method, double? MatchDistance, bool? LivenessPassed, string? RejectionReason, DateTime SubmittedAt, DateTime? ReviewedAt);

// ---------------- Statements, complaints, notifications, assistant ----------------
public record StatementLine(DateTime Date, string Type, string? Reference, string? PolicyNumber, string Description,
    decimal Paid, decimal Received);

public record StatementDto(DateTime From, DateTime To, string CustomerName, string? CustomerCode, decimal TotalPaid,
    decimal TotalReceived, IReadOnlyList<StatementLine> Lines);

public class ComplaintRequest
{
    [Required, StringLength(50, MinimumLength = 2)] public string Category { get; set; } = "General";
    [Required, StringLength(150, MinimumLength = 5)] public string Subject { get; set; } = string.Empty;
    [Required, StringLength(2000, MinimumLength = 10)] public string Message { get; set; } = string.Empty;
}

public record ComplaintDto(int Id, string? ComplaintNumber, string Category, string Subject, string Message, ComplaintStatus Status,
    string? AdminResponse, DateTime? RespondedAt, DateTime CreatedAt, DateTime UpdatedAt, string? CustomerName, string? CustomerCode);

public class RespondComplaintRequest
{
    [Required, StringLength(2000, MinimumLength = 2)] public string Response { get; set; } = string.Empty;
    [Required] public ComplaintStatus? Status { get; set; }
}

public record NotificationDto(int Id, string Title, string Message, string? TitleBn, string? MessageBn, string Type,
    string? Link, bool IsRead, DateTime CreatedAt);

public class AssistantRequest
{
    [Required, StringLength(500, MinimumLength = 1)] public string Message { get; set; } = string.Empty;
    [RegularExpression("^(en|bn)$")] public string Language { get; set; } = "en";
}

public record AssistantAction(string Label, string To);
public record AssistantReply(string Reply, string Intent, IReadOnlyList<AssistantAction> Actions, string Engine);

public record SupportInfoDto(string? Phone, string? Email, string? Hours);
