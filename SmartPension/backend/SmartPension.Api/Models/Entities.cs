using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace SmartPension.Api.Models;

// ============================================================================================
//  1. Users  (ASP.NET Core Identity adds AspNetRoles, AspNetUserRoles, AspNetUserTokens …)
// ============================================================================================
public class ApplicationUser : IdentityUser
{
    [MaxLength(150)] public string FullName { get; set; } = string.Empty;
    [MaxLength(5)] public string PreferredLanguage { get; set; } = "en";
    /// <summary>False = suspended / deactivated: the user cannot sign in.</summary>
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
    public Customer? Customer { get; set; }
    public Agent? Agent { get; set; }
    public ClaimOfficer? ClaimOfficer { get; set; }
}

// ============================================================================================
//  2. Customers
// ============================================================================================
public class Customer
{
    public int Id { get; set; }
    [MaxLength(255)] public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    /// <summary>Public customer number, e.g. CUS-2026-000012. Assigned after first save.</summary>
    [MaxLength(30)] public string? CustomerCode { get; set; }

    [MaxLength(150)] public string FullName { get; set; } = string.Empty;
    [MaxLength(150)] public string? FullNameBn { get; set; }
    [MaxLength(17)] public string NidNumber { get; set; } = string.Empty;
    public DateTime DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    [MaxLength(20)] public string Phone { get; set; } = string.Empty;
    [MaxLength(300)] public string Address { get; set; } = string.Empty;
    [MaxLength(100)] public string Occupation { get; set; } = string.Empty;
    [Precision(18, 2)] public decimal? MonthlyIncome { get; set; }

    public AccountStatus Status { get; set; } = AccountStatus.Active;
    [MaxLength(500)] public string? StatusReason { get; set; }

    /// <summary>Identity (KYC) review: NID documents + optional face enrolment, checked by an admin.</summary>
    public VerificationStatus KycStatus { get; set; } = VerificationStatus.NotSubmitted;
    [MaxLength(500)] public string? KycNote { get; set; }
    public DateTime? KycSubmittedAt { get; set; }
    public DateTime? KycReviewedAt { get; set; }
    [MaxLength(255)] public string? KycReviewedById { get; set; }
    [MaxLength(300)] public string? NidFrontPath { get; set; }
    [MaxLength(50)] public string? NidFrontContentType { get; set; }
    [MaxLength(300)] public string? NidBackPath { get; set; }
    [MaxLength(50)] public string? NidBackContentType { get; set; }

    /// <summary>Enrolled face: 128-number face-api.js descriptor (JSON array), used for AI matching.</summary>
    [MaxLength(4000)] public string? FaceDescriptor { get; set; }
    public DateTime? FaceEnrolledAt { get; set; }
    [MaxLength(300)] public string? FacePhotoPath { get; set; }

    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }

    /// <summary>Set when the account was opened from the pensioner registry (Pension ID + NID + date of birth + OTP).</summary>
    [MaxLength(30)] public string? PensionId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Policy> Policies { get; set; } = new List<Policy>();
    public ICollection<BankAccount> BankAccounts { get; set; } = new List<BankAccount>();
    public ICollection<Nominee> Nominees { get; set; } = new List<Nominee>();
    public ICollection<InsuranceClaim> Claims { get; set; } = new List<InsuranceClaim>();
    public ICollection<Complaint> Complaints { get; set; } = new List<Complaint>();
    public ICollection<FaceVerification> FaceVerifications { get; set; } = new List<FaceVerification>();
}

// ============================================================================================
//  3. Agents
// ============================================================================================
public class Agent
{
    public int Id { get; set; }
    [MaxLength(255)] public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    [MaxLength(30)] public string? AgentCode { get; set; }
    [MaxLength(150)] public string FullName { get; set; } = string.Empty;
    [MaxLength(20)] public string Phone { get; set; } = string.Empty;
    [MaxLength(100)] public string Region { get; set; } = string.Empty;
    [MaxLength(50)] public string? LicenseNumber { get; set; }
    /// <summary>Commission paid on each premium collected for the agent's policies (% of premium).</summary>
    [Precision(5, 2)] public decimal CommissionRatePercent { get; set; } = 5;
    public AccountStatus Status { get; set; } = AccountStatus.Active;
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Customer> Customers { get; set; } = new List<Customer>();
    public ICollection<Policy> Policies { get; set; } = new List<Policy>();
    public ICollection<Commission> Commissions { get; set; } = new List<Commission>();
}

// ============================================================================================
//  4. ClaimOfficers
// ============================================================================================
public class ClaimOfficer
{
    public int Id { get; set; }
    [MaxLength(255)] public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    [MaxLength(30)] public string? OfficerCode { get; set; }
    [MaxLength(150)] public string FullName { get; set; } = string.Empty;
    [MaxLength(20)] public string Phone { get; set; } = string.Empty;
    [MaxLength(100)] public string Department { get; set; } = "Claims";
    /// <summary>Claims up to this amount can be approved by the officer directly; larger ones go to an admin.</summary>
    [Precision(18, 2)] public decimal ApprovalLimit { get; set; } = 50000;
    public AccountStatus Status { get; set; } = AccountStatus.Active;
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  5. InsuranceTypes   6. InsurancePlans
// ============================================================================================
public class InsuranceType
{
    public int Id { get; set; }
    [MaxLength(20)] public string Code { get; set; } = string.Empty; // LIFE, HEALTH, VEHICLE …
    [MaxLength(100)] public string Name { get; set; } = string.Empty;
    [MaxLength(100)] public string? NameBn { get; set; }
    [MaxLength(1000)] public string Description { get; set; } = string.Empty;
    [MaxLength(1000)] public string? DescriptionBn { get; set; }
    /// <summary>Lucide icon name used by the frontend (e.g. "HeartPulse").</summary>
    [MaxLength(40)] public string Icon { get; set; } = "Shield";
    /// <summary>Label for the insured item on applications (e.g. "Vehicle registration number"); empty = none.</summary>
    [MaxLength(100)] public string? InsuredItemLabel { get; set; }
    /// <summary>Comma-separated claim categories offered on the claim form.</summary>
    [MaxLength(300)] public string ClaimCategories { get; set; } = "General";
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<InsurancePlan> Plans { get; set; } = new List<InsurancePlan>();
}

public class InsurancePlan
{
    public int Id { get; set; }
    public int InsuranceTypeId { get; set; }
    public InsuranceType? InsuranceType { get; set; }
    [MaxLength(30)] public string Code { get; set; } = string.Empty;
    [MaxLength(120)] public string Name { get; set; } = string.Empty;
    [MaxLength(120)] public string? NameBn { get; set; }
    [MaxLength(1000)] public string Description { get; set; } = string.Empty;
    /// <summary>What is covered (one item per line).</summary>
    [MaxLength(2000)] public string CoverageDetails { get; set; } = string.Empty;
    /// <summary>What is not covered (one item per line).</summary>
    [MaxLength(2000)] public string Exclusions { get; set; } = string.Empty;
    [MaxLength(3000)] public string Terms { get; set; } = string.Empty;
    /// <summary>Eligibility conditions in words (age and amount limits are also enforced from the fields below).</summary>
    [MaxLength(1000)] public string Eligibility { get; set; } = string.Empty;

    [Precision(18, 2)] public decimal MinCoverage { get; set; }
    [Precision(18, 2)] public decimal MaxCoverage { get; set; }
    /// <summary>Base yearly premium as a percentage of the coverage amount (e.g. 1.2 = 1.2 %).</summary>
    [Precision(7, 3)] public decimal BaseRatePercent { get; set; }
    /// <summary>Minimum yearly premium in BDT, applied after the rate.</summary>
    [Precision(18, 2)] public decimal MinAnnualPremium { get; set; }
    public int DurationMonths { get; set; } = 12;
    public int MinAge { get; set; } = 18;
    public int MaxAge { get; set; } = 65;
    /// <summary>True when the premium increases with the customer's age (life, health).</summary>
    public bool AgeRated { get; set; }
    /// <summary>Days after the start date before claims are accepted.</summary>
    public int WaitingPeriodDays { get; set; }
    /// <summary>Days after a due date before the policy lapses for non-payment.</summary>
    public int GracePeriodDays { get; set; } = 30;
    /// <summary>Late fee as % of the instalment, charged once the due date has passed.</summary>
    [Precision(5, 2)] public decimal LateFeePercent { get; set; } = 2;
    /// <summary>Amount deducted from every approved claim.</summary>
    [Precision(18, 2)] public decimal Deductible { get; set; }
    /// <summary>Share of the eligible loss the insurer pays (e.g. 80 for 20 % co-payment).</summary>
    [Precision(5, 2)] public decimal ClaimCoveragePercent { get; set; } = 100;
    /// <summary>Comma-separated list of the payment frequencies offered (Monthly,Quarterly,Yearly).</summary>
    [MaxLength(40)] public string AllowedFrequencies { get; set; } = "Monthly,Quarterly,Yearly";
    public bool RequiresNominee { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  7. Policies   8. PolicyDocuments
// ============================================================================================
public class Policy
{
    public int Id { get; set; }
    /// <summary>Unique number, e.g. POL-LIFE-2026-000031. Assigned when the application is saved.</summary>
    [MaxLength(40)] public string? PolicyNumber { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int InsurancePlanId { get; set; }
    public InsurancePlan? InsurancePlan { get; set; }
    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }

    [Precision(18, 2)] public decimal CoverageAmount { get; set; }
    public PaymentFrequency PaymentFrequency { get; set; }
    /// <summary>Yearly premium after age loading and discounts.</summary>
    [Precision(18, 2)] public decimal AnnualPremium { get; set; }
    /// <summary>Amount of each instalment.</summary>
    [Precision(18, 2)] public decimal InstallmentAmount { get; set; }
    [Precision(5, 2)] public decimal DiscountPercent { get; set; }
    public int DurationMonths { get; set; }
    [MaxLength(200)] public string? InsuredItem { get; set; }
    [MaxLength(1000)] public string? ApplicationNote { get; set; }

    public PolicyStatus Status { get; set; } = PolicyStatus.Pending;
    [MaxLength(500)] public string? StatusReason { get; set; }
    public DateTime AppliedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(255)] public string? ReviewedById { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? ActivatedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? ExpiryReminderSentAt { get; set; }
    /// <summary>Set on a renewal: the policy it continues.</summary>
    public int? RenewedFromPolicyId { get; set; }
    public bool IsRenewed { get; set; }
    [MaxLength(255)] public string? CreatedByUserId { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<PremiumPayment> Premiums { get; set; } = new List<PremiumPayment>();
    public ICollection<PolicyDocument> Documents { get; set; } = new List<PolicyDocument>();
    public ICollection<InsuranceClaim> Claims { get; set; } = new List<InsuranceClaim>();
}

public class PolicyDocument
{
    public int Id { get; set; }
    public int PolicyId { get; set; }
    public Policy? Policy { get; set; }
    [MaxLength(60)] public string DocumentType { get; set; } = "Supporting";
    [MaxLength(200)] public string FileName { get; set; } = string.Empty;
    [MaxLength(300)] public string FilePath { get; set; } = string.Empty;
    [MaxLength(80)] public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    [MaxLength(255)] public string? UploadedById { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  9. PremiumPayments  (instalment schedule + payment record + invoice / receipt numbers)
// ============================================================================================
public class PremiumPayment
{
    public int Id { get; set; }
    public int PolicyId { get; set; }
    public Policy? Policy { get; set; }
    public int InstallmentNumber { get; set; }
    public DateTime DueDate { get; set; }
    [Precision(18, 2)] public decimal Amount { get; set; }
    [Precision(18, 2)] public decimal LateFee { get; set; }
    [Precision(18, 2)] public decimal AmountPaid { get; set; }
    public PremiumStatus Status { get; set; } = PremiumStatus.Pending;
    [MaxLength(30)] public string? InvoiceNumber { get; set; }
    [MaxLength(30)] public string? ReceiptNumber { get; set; }
    public PaymentMethod? Method { get; set; }
    /// <summary>Gateway / bank reference of the payment.</summary>
    [MaxLength(60)] public string? TransactionId { get; set; }
    public DateTime? PaidAt { get; set; }
    [MaxLength(255)] public string? RecordedById { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  10. Claims   11. ClaimDocuments   12. ClaimPayments
// ============================================================================================
public class InsuranceClaim
{
    public int Id { get; set; }
    [MaxLength(30)] public string? ClaimNumber { get; set; }
    public int PolicyId { get; set; }
    public Policy? Policy { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(60)] public string Category { get; set; } = "General";
    public DateTime IncidentDate { get; set; }
    [Precision(18, 2)] public decimal ClaimAmount { get; set; }
    [MaxLength(2000)] public string Description { get; set; } = string.Empty;
    public int? BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }

    public ClaimStatus Status { get; set; } = ClaimStatus.Submitted;
    public int? AssignedOfficerId { get; set; }
    public ClaimOfficer? AssignedOfficer { get; set; }
    public bool CustomerVerified { get; set; }
    public bool PolicyVerified { get; set; }
    public bool DocumentsVerified { get; set; }
    [MaxLength(2000)] public string? OfficerNotes { get; set; }
    public ClaimRecommendation? Recommendation { get; set; }
    [Precision(18, 2)] public decimal? RecommendedAmount { get; set; }
    [Precision(18, 2)] public decimal? ApprovedAmount { get; set; }
    [MaxLength(1000)] public string? DecisionReason { get; set; }
    [MaxLength(255)] public string? DecidedById { get; set; }
    [MaxLength(30)] public string? DecidedByRole { get; set; }

    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewStartedAt { get; set; }
    public DateTime? RecommendedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ClaimDocument> Documents { get; set; } = new List<ClaimDocument>();
    public ClaimPayment? Payment { get; set; }
}

public class ClaimDocument
{
    public int Id { get; set; }
    public int ClaimId { get; set; }
    public InsuranceClaim? Claim { get; set; }
    [MaxLength(60)] public string DocumentType { get; set; } = "Supporting";
    [MaxLength(200)] public string FileName { get; set; } = string.Empty;
    [MaxLength(300)] public string FilePath { get; set; } = string.Empty;
    [MaxLength(80)] public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    [MaxLength(255)] public string? UploadedById { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

public class ClaimPayment
{
    public int Id { get; set; }
    public int ClaimId { get; set; }
    public InsuranceClaim? Claim { get; set; }
    public int BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }
    [Precision(18, 2)] public decimal Amount { get; set; }
    public ClaimPaymentStatus Status { get; set; } = ClaimPaymentStatus.Pending;
    [MaxLength(60)] public string? Reference { get; set; }
    [MaxLength(500)] public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
    [MaxLength(255)] public string? ProcessedById { get; set; }
}

// ============================================================================================
//  13. BankAccounts   14. BankVerifications
// ============================================================================================
public class BankAccount
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(120)] public string BankName { get; set; } = string.Empty;
    [MaxLength(120)] public string BranchName { get; set; } = string.Empty;
    [MaxLength(150)] public string AccountHolderName { get; set; } = string.Empty;
    [MaxLength(30)] public string AccountNumber { get; set; } = string.Empty;
    [MaxLength(20)] public string? RoutingNumber { get; set; }
    public bool IsPrimary { get; set; }
    public VerificationStatus Status { get; set; } = VerificationStatus.Pending;
    [MaxLength(500)] public string? RejectionReason { get; set; }
    public DateTime? VerifiedAt { get; set; }
    [MaxLength(255)] public string? VerifiedById { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<BankVerification> Verifications { get; set; } = new List<BankVerification>();
}

/// <summary>History of every submission / change / decision on a bank account.</summary>
public class BankVerification
{
    public int Id { get; set; }
    public int BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }
    /// <summary>Submitted, Updated, Verified, Rejected, Removed.</summary>
    [MaxLength(30)] public string Action { get; set; } = "Submitted";
    public VerificationStatus StatusAfter { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
    [MaxLength(255)] public string? ActorId { get; set; }
    [MaxLength(150)] public string? ActorName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  15. Nominees
// ============================================================================================
public class Nominee
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(150)] public string FullName { get; set; } = string.Empty;
    [MaxLength(50)] public string Relationship { get; set; } = string.Empty;
    [MaxLength(17)] public string? NidNumber { get; set; }
    [MaxLength(20)] public string? Phone { get; set; }
    public DateTime? DateOfBirth { get; set; }
    [Precision(5, 2)] public decimal SharePercentage { get; set; }
    [MaxLength(300)] public string? DocumentPath { get; set; }
    [MaxLength(80)] public string? DocumentContentType { get; set; }
    [MaxLength(200)] public string? DocumentName { get; set; }
    public VerificationStatus Status { get; set; } = VerificationStatus.Pending;
    [MaxLength(500)] public string? ReviewNote { get; set; }
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(255)] public string? ReviewedById { get; set; }
    /// <summary>Removed nominees are kept (soft delete) so the history is complete.</summary>
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  16. Notifications
// ============================================================================================
public class Notification
{
    public int Id { get; set; }
    [MaxLength(255)] public string UserId { get; set; } = string.Empty;
    [MaxLength(150)] public string Title { get; set; } = string.Empty;
    [MaxLength(500)] public string Message { get; set; } = string.Empty;
    [MaxLength(150)] public string? TitleBn { get; set; }
    [MaxLength(500)] public string? MessageBn { get; set; }
    [MaxLength(30)] public string Type { get; set; } = "info";
    [MaxLength(200)] public string? Link { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  17. Complaints
// ============================================================================================
public class Complaint
{
    public int Id { get; set; }
    [MaxLength(30)] public string? ComplaintNumber { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(50)] public string Category { get; set; } = "General";
    [MaxLength(150)] public string Subject { get; set; } = string.Empty;
    [MaxLength(2000)] public string Message { get; set; } = string.Empty;
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Open;
    [MaxLength(2000)] public string? AdminResponse { get; set; }
    [MaxLength(255)] public string? RespondedById { get; set; }
    public DateTime? RespondedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  18. Commissions
// ============================================================================================
public class Commission
{
    public int Id { get; set; }
    public int AgentId { get; set; }
    public Agent? Agent { get; set; }
    public int PolicyId { get; set; }
    public Policy? Policy { get; set; }
    public int? PremiumPaymentId { get; set; }
    public PremiumPayment? PremiumPayment { get; set; }
    [Precision(18, 2)] public decimal PremiumAmount { get; set; }
    [Precision(5, 2)] public decimal RatePercent { get; set; }
    [Precision(18, 2)] public decimal Amount { get; set; }
    public CommissionStatus Status { get; set; } = CommissionStatus.Pending;
    [MaxLength(60)] public string? PayoutReference { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
}

// ============================================================================================
//  19. FaceVerifications
// ============================================================================================
public class FaceVerification
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public FaceCheckPurpose Purpose { get; set; } = FaceCheckPurpose.Verification;
    [MaxLength(300)] public string PhotoPath { get; set; } = string.Empty;
    [MaxLength(50)] public string PhotoContentType { get; set; } = "image/jpeg";
    public VerificationStatus Status { get; set; } = VerificationStatus.Pending;
    /// <summary>AI-Enrollment, AI (match passed), AI-Failed or Manual (photo reviewed by an admin).</summary>
    [MaxLength(30)] public string Method { get; set; } = "Manual";
    /// <summary>Euclidean distance between the live face and the enrolled face (lower = more similar).</summary>
    public double? MatchDistance { get; set; }
    public bool? LivenessPassed { get; set; }
    [MaxLength(100)] public string? LivenessChallenge { get; set; }
    [MaxLength(500)] public string? RejectionReason { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(255)] public string? ReviewedById { get; set; }
}

// ============================================================================================
//  20. AuditLogs   21. SystemSettings
// ============================================================================================
public class AuditLog
{
    public long Id { get; set; }
    [MaxLength(255)] public string? UserId { get; set; }
    [MaxLength(256)] public string? UserEmail { get; set; }
    [MaxLength(30)] public string? UserRole { get; set; }
    [MaxLength(100)] public string Action { get; set; } = string.Empty;
    [MaxLength(60)] public string EntityType { get; set; } = string.Empty;
    [MaxLength(60)] public string? EntityId { get; set; }
    [MaxLength(1000)] public string? Details { get; set; }
    [MaxLength(64)] public string? IpAddress { get; set; }
    [MaxLength(300)] public string? UserAgent { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SystemSetting
{
    [Key, MaxLength(80)] public string Key { get; set; } = string.Empty;
    [MaxLength(500)] public string Value { get; set; } = string.Empty;
    [MaxLength(200)] public string? Description { get; set; }
    [MaxLength(30)] public string Group { get; set; } = "General";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  22. PensionRecords — pensioner registry (master list imported from CSV)
// ============================================================================================
/// <summary>
/// One row of the official pensioner list. A customer signs in with Pension ID + NID + date of birth;
/// when all match an active record an OTP is sent to the registry phone. The first successful sign-in creates the customer account
/// from this record (identity verified automatically) and links it here.
/// </summary>
public class PensionRecord
{
    public int Id { get; set; }
    [MaxLength(30)] public string PensionId { get; set; } = string.Empty;
    [MaxLength(150)] public string FullName { get; set; } = string.Empty;
    [MaxLength(150)] public string? FullNameBn { get; set; }
    [MaxLength(17)] public string NidNumber { get; set; } = string.Empty;
    public DateTime DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public PensionType PensionType { get; set; }
    [MaxLength(150)] public string FormerOrganization { get; set; } = string.Empty;
    [MaxLength(100)] public string Designation { get; set; } = string.Empty;
    [MaxLength(50)] public string? EmployeeId { get; set; }
    public DateTime RetirementDate { get; set; }
    [Precision(18, 2)] public decimal LastBasicSalary { get; set; }
    [Precision(18, 2)] public decimal MonthlyPensionAmount { get; set; }
    [MaxLength(20)] public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Customer account opened from this record (null = nobody has signed in with it yet).</summary>
    public int? ClaimedByCustomerId { get; set; }
    public DateTime? ClaimedAt { get; set; }
    [MaxLength(60)] public string? ImportBatch { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ============================================================================================
//  23. PensionTransactions — pension account ledger   24. PensionWithdrawals — money taken out
// ============================================================================================
/// <summary>
/// One line of a pensioner's pension account. The balance is the sum of credits minus debits; BalanceAfter keeps the running
/// balance for the statement. Monthly credits carry their Period ("2026-12"), unique per customer, so a month is never paid twice.
/// </summary>
public class PensionTransaction
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public PensionTxnType Type { get; set; }
    [Precision(18, 2)] public decimal Amount { get; set; }
    [Precision(18, 2)] public decimal BalanceAfter { get; set; }
    [MaxLength(200)] public string Description { get; set; } = string.Empty;
    /// <summary>Month of a monthly pension credit, "yyyy-MM" (null for withdrawals).</summary>
    [MaxLength(7)] public string? Period { get; set; }
    public int? WithdrawalId { get; set; }
    public PensionWithdrawal? Withdrawal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(255)] public string? CreatedById { get; set; }
}

public class PensionWithdrawal
{
    public int Id { get; set; }
    /// <summary>Public number, e.g. WDL-2026-000007. Assigned after first save.</summary>
    [MaxLength(30)] public string? WithdrawalNumber { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }
    [Precision(18, 2)] public decimal Amount { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
    public WithdrawalStatus Status { get; set; } = WithdrawalStatus.Pending;
    [MaxLength(500)] public string? RejectionReason { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(255)] public string? ReviewedById { get; set; }
    public DateTime? PaidAt { get; set; }
    [MaxLength(60)] public string? Reference { get; set; }
    [MaxLength(255)] public string? PaidById { get; set; }
    public DateTime? CancelledAt { get; set; }
}
