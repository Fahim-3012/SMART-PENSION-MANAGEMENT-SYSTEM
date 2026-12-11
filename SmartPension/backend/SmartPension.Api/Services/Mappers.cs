using Microsoft.EntityFrameworkCore;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>Entity → DTO mapping. Each mapper notes the navigation properties it needs (use the Include helpers below).</summary>
public static class Mappers
{
    private static string[] SplitList(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // ----- Include helpers -----
    public static IQueryable<Policy> WithSummary(this IQueryable<Policy> q) =>
        q.Include(p => p.Customer).Include(p => p.Agent).Include(p => p.InsurancePlan).ThenInclude(pl => pl!.InsuranceType);

    public static IQueryable<PremiumPayment> WithSummary(this IQueryable<PremiumPayment> q) =>
        q.Include(p => p.Policy).ThenInclude(p => p!.InsurancePlan).Include(p => p.Policy).ThenInclude(p => p!.Customer);

    public static IQueryable<InsuranceClaim> WithSummary(this IQueryable<InsuranceClaim> q) =>
        q.Include(c => c.Customer).Include(c => c.AssignedOfficer)
         .Include(c => c.Policy).ThenInclude(p => p!.InsurancePlan).ThenInclude(pl => pl!.InsuranceType);

    public static IQueryable<Commission> WithSummary(this IQueryable<Commission> q) =>
        q.Include(c => c.Agent).Include(c => c.PremiumPayment).Include(c => c.Policy).ThenInclude(p => p!.Customer);

    // ----- Types & plans (plan needs InsuranceType) -----
    public static InsuranceTypeDto ToDto(this InsuranceType t, int planCount = 0) => new(
        t.Id, t.Code, t.Name, t.NameBn, t.Description, t.DescriptionBn, t.Icon, t.InsuredItemLabel,
        SplitList(t.ClaimCategories), t.IsActive, t.SortOrder, planCount);

    public static InsurancePlanDto ToDto(this InsurancePlan p, int policyCount = 0) => new(
        p.Id, p.InsuranceTypeId, p.InsuranceType?.Code ?? string.Empty, p.InsuranceType?.Name ?? string.Empty,
        p.InsuranceType?.NameBn, p.InsuranceType?.Icon ?? "Shield", p.InsuranceType?.InsuredItemLabel,
        p.Code, p.Name, p.NameBn, p.Description, p.CoverageDetails, p.Exclusions, p.Terms, p.Eligibility,
        p.MinCoverage, p.MaxCoverage, p.BaseRatePercent, p.MinAnnualPremium, p.DurationMonths, p.MinAge, p.MaxAge, p.AgeRated,
        p.WaitingPeriodDays, p.GracePeriodDays, p.LateFeePercent, p.Deductible, p.ClaimCoveragePercent,
        SplitList(p.AllowedFrequencies), p.RequiresNominee, p.IsActive, policyCount);

    // ----- Policies (needs Customer, Agent, InsurancePlan.InsuranceType) -----
    public static PolicySummaryDto ToSummary(this Policy p) => new(
        p.Id, p.PolicyNumber, p.CustomerId, p.Customer?.FullName ?? string.Empty, p.Customer?.CustomerCode, p.InsurancePlanId,
        p.InsurancePlan?.Name ?? string.Empty, p.InsurancePlan?.NameBn, p.InsurancePlan?.InsuranceType?.Code ?? string.Empty,
        p.InsurancePlan?.InsuranceType?.Name ?? string.Empty, p.InsurancePlan?.InsuranceType?.NameBn,
        p.InsurancePlan?.InsuranceType?.Icon ?? "Shield", p.CoverageAmount, p.PaymentFrequency, p.InstallmentAmount,
        p.AnnualPremium, p.Status, p.StartDate, p.EndDate, p.AppliedAt, p.AgentId, p.Agent?.FullName, p.IsRenewed,
        p.RenewedFromPolicyId);

    // ----- Premiums (needs Policy.InsurancePlan, Policy.Customer) -----
    public static PremiumDto ToDto(this PremiumPayment x, DateTime? now = null)
    {
        var plan = x.Policy?.InsurancePlan;
        var lateFee = x.Status == PremiumStatus.Paid ? x.LateFee
            : plan != null ? PolicyService.LateFeeFor(x, plan, now ?? DateTime.UtcNow) : x.LateFee;
        return new PremiumDto(x.Id, x.PolicyId, x.Policy?.PolicyNumber, plan?.Name ?? string.Empty, x.InstallmentNumber, x.DueDate,
            x.Amount, lateFee, x.Amount + lateFee, x.AmountPaid, x.Status, x.InvoiceNumber, x.ReceiptNumber, x.Method,
            x.TransactionId, x.PaidAt, x.Note, x.Policy?.CustomerId ?? 0, x.Policy?.Customer?.FullName, x.Policy?.Customer?.CustomerCode);
    }

    // ----- Claims (needs Customer, AssignedOfficer, Policy.InsurancePlan.InsuranceType) -----
    public static ClaimSummaryDto ToSummary(this InsuranceClaim c) => new(
        c.Id, c.ClaimNumber, c.PolicyId, c.Policy?.PolicyNumber, c.Policy?.InsurancePlan?.Name ?? string.Empty,
        c.Policy?.InsurancePlan?.InsuranceType?.Code ?? string.Empty, c.CustomerId, c.Customer?.FullName ?? string.Empty,
        c.Customer?.CustomerCode, c.Category, c.IncidentDate, c.ClaimAmount, c.RecommendedAmount, c.ApprovedAmount, c.Status,
        c.AssignedOfficerId, c.AssignedOfficer?.FullName, c.SubmittedAt, c.DecidedAt);

    // ----- Claim payments (needs Claim.Customer, BankAccount) -----
    public static ClaimPaymentDto ToDto(this ClaimPayment p) => new(
        p.Id, p.ClaimId, p.Claim?.ClaimNumber, p.Claim?.Customer?.FullName, p.Claim?.Customer?.CustomerCode, p.Amount, p.Status,
        p.Reference, p.FailureReason, p.BankAccount?.BankName ?? string.Empty, Mask.Tail(p.BankAccount?.AccountNumber),
        p.CreatedAt, p.PaidAt);

    public static DocumentDto ToDto(this PolicyDocument d) => new(d.Id, d.DocumentType, d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt);
    public static DocumentDto ToDto(this ClaimDocument d) => new(d.Id, d.DocumentType, d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt);

    // ----- Bank, nominees -----
    public static BankAccountDto ToDto(this BankAccount b) => new(
        b.Id, b.BankName, b.BranchName, b.AccountHolderName, Mask.Tail(b.AccountNumber), b.RoutingNumber,
        b.IsPrimary, b.Status, b.RejectionReason, b.VerifiedAt, b.CreatedAt, b.UpdatedAt);

    public static BankVerificationDto ToDto(this BankVerification v) => new(
        v.Id, v.BankAccountId, v.Action, v.StatusAfter, v.Note, v.ActorName, v.CreatedAt);

    public static NomineeDto ToDto(this Nominee n) => new(
        n.Id, n.FullName, n.Relationship, string.IsNullOrEmpty(n.NidNumber) ? null : Mask.Tail(n.NidNumber, 3),
        n.Phone, n.DateOfBirth, n.SharePercentage, n.DocumentPath != null, n.DocumentName, n.Status, n.ReviewNote,
        n.IsDeleted, n.DeletedAt, n.CreatedAt, n.UpdatedAt);

    // ----- Customers (profile needs Agent) -----
    public static CustomerProfileDto ToProfileDto(this Customer c, string email, bool emailConfirmed) => new(
        c.Id, c.CustomerCode, c.FullName, c.FullNameBn, email, emailConfirmed, Mask.Tail(c.NidNumber, 3), c.DateOfBirth,
        PremiumCalculator.AgeOn(c.DateOfBirth, DateTime.UtcNow), c.Gender, c.Phone, c.Address, c.Occupation, c.MonthlyIncome,
        c.Status, c.StatusReason, c.KycStatus, c.KycNote, c.KycSubmittedAt, c.KycReviewedAt, c.NidFrontPath != null,
        c.NidBackPath != null, c.FaceDescriptor != null, c.FaceEnrolledAt, c.AgentId, c.Agent?.FullName, c.Agent?.Phone,
        c.Agent?.AgentCode, c.CreatedAt);

    public static CustomerBriefDto ToBrief(this Customer c, string email) => new(
        c.Id, c.CustomerCode, c.FullName, c.Phone, email, Mask.Tail(c.NidNumber, 3), c.DateOfBirth, c.KycStatus, c.Status);

    public static FaceVerificationDto ToDto(this FaceVerification f) => new(
        f.Id, f.Purpose, f.Status, f.Method, f.MatchDistance, f.LivenessPassed, f.RejectionReason, f.SubmittedAt, f.ReviewedAt);

    public static NotificationDto ToDto(this Notification n) => new(
        n.Id, n.Title, n.Message, n.TitleBn, n.MessageBn, n.Type, n.Link, n.IsRead, n.CreatedAt);

    public static ComplaintDto ToDto(this Complaint c) => new(
        c.Id, c.ComplaintNumber, c.Category, c.Subject, c.Message, c.Status, c.AdminResponse, c.RespondedAt, c.CreatedAt,
        c.UpdatedAt, c.Customer?.FullName, c.Customer?.CustomerCode);

    // ----- Commissions (needs Agent, PremiumPayment, Policy.Customer) -----
    public static CommissionDto ToDto(this Commission c) => new(
        c.Id, c.AgentId, c.Agent?.FullName ?? string.Empty, c.Agent?.AgentCode, c.PolicyId, c.Policy?.PolicyNumber,
        c.Policy?.Customer?.FullName ?? string.Empty, c.PremiumPayment?.InstallmentNumber, c.PremiumAmount, c.RatePercent,
        c.Amount, c.Status, c.PayoutReference, c.CreatedAt, c.PaidAt);
}
