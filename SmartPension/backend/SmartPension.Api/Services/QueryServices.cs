using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>Builds the detailed policy and claim views shared by the customer, agent, officer and admin screens.</summary>
public class DetailBuilder(AppDbContext db, ClaimService claims, SettingsService settings)
{
    public async Task<PolicyDetailDto> PolicyAsync(int policyId, Func<Policy, bool>? guard = null)
    {
        var p = await db.Policies.WithSummary()
            .Include(x => x.Premiums).Include(x => x.Documents)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == policyId) ?? throw new AppException("Policy not found.", 404);
        if (guard != null && !guard(p)) throw new AppException("Policy not found.", 404);

        var now = DateTime.UtcNow;
        var policyClaims = await db.Claims.WithSummary().Where(c => c.PolicyId == p.Id).OrderByDescending(c => c.SubmittedAt).ToListAsync();
        var premiums = p.Premiums.OrderBy(x => x.InstallmentNumber).Select(x => x.ToDto(now)).ToList();
        var open = premiums.Where(x => x.Status is PremiumStatus.Pending or PremiumStatus.Overdue).ToList();
        var next = open.OrderBy(x => x.InstallmentNumber).FirstOrDefault();
        var remaining = await claims.RemainingCoverageAsync(p);
        var stats = new PolicyStatsDto(
            premiums.Where(x => x.Status == PremiumStatus.Paid).Sum(x => x.AmountPaid),
            open.Sum(x => x.AmountDue), premiums.Count(x => x.Status == PremiumStatus.Paid), premiums.Count,
            policyClaims.Where(c => c.Status is ClaimStatus.Approved or ClaimStatus.Paid).Sum(c => c.ApprovedAmount ?? 0),
            remaining, next?.DueDate, next?.AmountDue);

        var window = await settings.GetIntAsync(SettingKeys.RenewalWindowDays, 60);
        var today = now.Date;
        var hasOpenClaim = policyClaims.Any(c => PolicyService.OpenClaimStatuses.Contains(c.Status));
        var actions = new PolicyActionsDto(
            CanRenew: p.Status is PolicyStatus.Active or PolicyStatus.Expired && !p.IsRenewed && p.EndDate.HasValue
                      && p.EndDate.Value.Date <= today.AddDays(window) && p.EndDate.Value.Date >= today.AddDays(-window),
            CanCancel: p.Status is PolicyStatus.Pending or PolicyStatus.Approved or PolicyStatus.Active or PolicyStatus.Lapsed && !hasOpenClaim,
            CanClaim: p.Status == PolicyStatus.Active,
            CanPay: p.Status is PolicyStatus.Approved or PolicyStatus.Active or PolicyStatus.Lapsed && open.Count > 0,
            CanUpload: p.Status is not (PolicyStatus.Cancelled or PolicyStatus.Rejected or PolicyStatus.Expired));

        string? fromNumber = p.RenewedFromPolicyId is { } fromId
            ? await db.Policies.Where(x => x.Id == fromId).Select(x => x.PolicyNumber).FirstOrDefaultAsync() : null;
        var renewedTo = await db.Policies.Where(x => x.RenewedFromPolicyId == p.Id)
            .Select(x => new { x.Id, x.PolicyNumber }).FirstOrDefaultAsync();
        var email = await db.Users.Where(u => u.Id == p.Customer!.UserId).Select(u => u.Email).FirstOrDefaultAsync() ?? string.Empty;

        return new PolicyDetailDto(p.ToSummary(), p.InsurancePlan!.ToDto(), p.DiscountPercent, p.DurationMonths, p.InsuredItem,
            p.ApplicationNote, p.StatusReason, p.ReviewedAt, p.ActivatedAt, p.CancelledAt, fromNumber, renewedTo?.Id,
            renewedTo?.PolicyNumber, premiums, p.Documents.OrderByDescending(d => d.UploadedAt).Select(d => d.ToDto()).ToList(),
            policyClaims.Select(c => c.ToSummary()).ToList(), stats, actions, p.Customer!.ToBrief(email));
    }

    /// <param name="officer">Set when a claim officer is viewing (enables the officer's own decision limit).</param>
    public async Task<ClaimDetailDto> ClaimAsync(int claimId, Func<InsuranceClaim, bool>? guard = null, ClaimOfficer? officer = null,
        bool viewerIsAdmin = false)
    {
        var c = await db.Claims.WithSummary()
            .Include(x => x.Policy).ThenInclude(p => p!.Agent)
            .Include(x => x.Documents).Include(x => x.BankAccount)
            .Include(x => x.Payment).ThenInclude(pp => pp!.BankAccount)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == claimId) ?? throw new AppException("Claim not found.", 404);
        if (guard != null && !guard(c)) throw new AppException("Claim not found.", 404);

        ClaimCalculationDto? calc = c.Status == ClaimStatus.Withdrawn ? null : await claims.CalculateAsync(c);
        var open = c.Status is ClaimStatus.Submitted or ClaimStatus.UnderReview or ClaimStatus.Recommended;
        var canDecide = viewerIsAdmin ? open
            : officer != null && c.AssignedOfficerId == officer.Id && c.Status == ClaimStatus.UnderReview && c.ClaimAmount <= officer.ApprovalLimit;
        var email = await db.Users.Where(u => u.Id == c.Customer!.UserId).Select(u => u.Email).FirstOrDefaultAsync() ?? string.Empty;

        return new ClaimDetailDto(c.ToSummary(), c.Description, c.BankAccount?.ToDto(), c.CustomerVerified, c.PolicyVerified,
            c.DocumentsVerified, c.OfficerNotes, c.Recommendation, c.ReviewStartedAt, c.RecommendedAt, c.DecisionReason,
            c.DecidedByRole, c.PaidAt, c.Documents.OrderByDescending(d => d.UploadedAt).Select(d => d.ToDto()).ToList(),
            c.Payment?.ToDto(), calc, c.Policy!.ToSummary(), c.Customer!.ToBrief(email), officer?.ApprovalLimit, canDecide);
    }

    /// <summary>Customer statement: premiums paid and claim payouts received in a period.</summary>
    public async Task<StatementDto> StatementAsync(Customer customer, DateTime? from, DateTime? to)
    {
        var end = (to ?? DateTime.UtcNow).Date;
        var start = (from ?? end.AddMonths(-12)).Date;
        if (start > end) throw new AppException("'From' date must be before 'To' date.");
        if ((end - start).TotalDays > 366 * 5) throw new AppException("Please choose a period of 5 years or less.");
        var endEx = end.AddDays(1);

        var paid = await db.PremiumPayments.Include(p => p.Policy).ThenInclude(p => p!.InsurancePlan)
            .Where(p => p.Policy!.CustomerId == customer.Id && p.Status == PremiumStatus.Paid && p.PaidAt >= start && p.PaidAt < endEx)
            .ToListAsync();
        var payouts = await db.ClaimPayments.Include(p => p.Claim).ThenInclude(c => c!.Policy)
            .Where(p => p.Claim!.CustomerId == customer.Id && p.Status == ClaimPaymentStatus.Paid && p.PaidAt >= start && p.PaidAt < endEx)
            .ToListAsync();

        var lines = paid.Select(p => new StatementLine(p.PaidAt!.Value, "Premium", p.ReceiptNumber, p.Policy!.PolicyNumber,
                $"{p.Policy.InsurancePlan!.Name} – instalment {p.InstallmentNumber}" + (p.LateFee > 0 ? $" (incl. late fee {p.LateFee:N2})" : ""),
                p.AmountPaid, 0))
            .Concat(payouts.Select(p => new StatementLine(p.PaidAt!.Value, "ClaimPayout", p.Reference, p.Claim!.Policy!.PolicyNumber,
                $"Claim {p.Claim.ClaimNumber} payout", 0, p.Amount)))
            .OrderBy(l => l.Date).ToList();
        return new StatementDto(start, end, customer.FullName, customer.CustomerCode, lines.Sum(l => l.Paid), lines.Sum(l => l.Received), lines);
    }
}

/// <summary>
/// One report engine for every role. Types: customers, policies, premiums, payments, claims, claim-decisions, agents,
/// commissions, revenue-monthly, revenue-yearly. Agents get their own data only; officers get claim reports.
/// </summary>
public class ReportService(AppDbContext db)
{
    private const int MaxRows = 5000;

    public static readonly (string Type, string Title)[] Types =
    {
        ("customers", "Customer report"), ("policies", "Insurance policy report"), ("premiums", "Premium collection report"),
        ("payments", "Payment history report"), ("claims", "Claim report"), ("claim-decisions", "Approved and rejected claims"),
        ("agents", "Agent performance report"), ("commissions", "Commission report"),
        ("revenue-monthly", "Monthly revenue report"), ("revenue-yearly", "Yearly revenue report"),
    };

    public static readonly string[] AgentTypes = { "policies", "premiums", "commissions" };
    public static readonly string[] OfficerTypes = { "claims", "claim-decisions" };

    private static ReportColumn Col(string key, string label, string kind = "text") => new(key, label, kind);

    public async Task<ReportResult> BuildAsync(string type, DateTime? from, DateTime? to, int? agentId = null)
    {
        var end = (to ?? DateTime.UtcNow).Date;
        var start = (from ?? new DateTime(end.Year, end.Month, 1)).Date;
        if (start > end) throw new AppException("'From' date must be before 'To' date.");
        if ((end - start).TotalDays > 366 * 10) throw new AppException("Please choose a period of 10 years or less.");
        var endEx = end.AddDays(1);
        var title = Types.FirstOrDefault(t => t.Type == type).Title ?? throw new AppException("Unknown report type.", 404);

        return type switch
        {
            "customers" => await Customers(start, endEx, end, title),
            "policies" => await PoliciesReport(start, endEx, end, title, agentId),
            "premiums" => await Premiums(start, endEx, end, title, agentId),
            "payments" => await Payments(start, endEx, end, title),
            "claims" => await Claims(start, endEx, end, title, decisionsOnly: false),
            "claim-decisions" => await Claims(start, endEx, end, title, decisionsOnly: true),
            "agents" => await Agents(start, endEx, end, title),
            "commissions" => await Commissions(start, endEx, end, title, agentId),
            "revenue-monthly" => await Revenue(start, endEx, end, title, yearly: false),
            "revenue-yearly" => await Revenue(start, endEx, end, title, yearly: true),
            _ => throw new AppException("Unknown report type.", 404)
        };
    }

    private static List<ReportBar> ByMonth<T>(IEnumerable<T> items, Func<T, DateTime> date, Func<T, decimal> value,
        DateTime start, DateTime end, Func<T, decimal>? value2 = null)
    {
        var first = new DateTime(start.Year, start.Month, 1);
        var months = Math.Min(((end.Year - first.Year) * 12) + end.Month - first.Month + 1, 60);
        var list = items.ToList();
        return Enumerable.Range(0, Math.Max(1, months)).Select(i =>
        {
            var m = first.AddMonths(i);
            var inMonth = list.Where(x => date(x).Year == m.Year && date(x).Month == m.Month).ToList();
            return new ReportBar(m.ToString("MMM yy"), inMonth.Sum(value), value2 == null ? 0 : inMonth.Sum(value2));
        }).ToList();
    }

    private async Task<ReportResult> Customers(DateTime start, DateTime endEx, DateTime end, string title)
    {
        var list = await db.Customers.Include(c => c.User).Include(c => c.Agent)
            .Where(c => c.CreatedAt >= start && c.CreatedAt < endEx).OrderBy(c => c.CreatedAt).Take(MaxRows + 1).ToListAsync();
        var ids = list.Select(c => c.Id).ToList();
        var policyCounts = await db.Policies.Where(p => ids.Contains(p.CustomerId))
            .GroupBy(p => p.CustomerId).Select(g => new { g.Key, Total = g.Count(), Active = g.Count(p => p.Status == PolicyStatus.Active) })
            .ToDictionaryAsync(x => x.Key);
        var rows = list.Take(MaxRows).Select(c => new Dictionary<string, object?>
        {
            ["code"] = c.CustomerCode, ["name"] = c.FullName, ["email"] = c.User?.Email, ["phone"] = c.Phone,
            ["kyc"] = c.KycStatus.ToString(), ["status"] = c.Status.ToString(), ["agent"] = c.Agent?.FullName,
            ["policies"] = policyCounts.TryGetValue(c.Id, out var pc) ? pc.Total : 0,
            ["active"] = policyCounts.TryGetValue(c.Id, out var pa) ? pa.Active : 0, ["registered"] = c.CreatedAt
        }).ToList();
        return new ReportResult("customers", title, start, end,
            new[] { Col("code", "Customer no."), Col("name", "Name"), Col("email", "Email"), Col("phone", "Phone"), Col("kyc", "KYC", "status"),
                Col("status", "Status", "status"), Col("agent", "Agent"), Col("policies", "Policies", "number"), Col("active", "Active", "number"),
                Col("registered", "Registered", "date") },
            rows,
            new[] { new ReportTotal("New customers", list.Count, "number"),
                new ReportTotal("Identity verified", list.Count(c => c.KycStatus == VerificationStatus.Verified), "number"),
                new ReportTotal("Total customers (all time)", await db.Customers.CountAsync(), "number") },
            ByMonth(list, c => c.CreatedAt, _ => 1, start, end), "New customers", null, list.Count > MaxRows);
    }

    private async Task<ReportResult> PoliciesReport(DateTime start, DateTime endEx, DateTime end, string title, int? agentId)
    {
        var q = db.Policies.WithSummary().Where(p => p.AppliedAt >= start && p.AppliedAt < endEx);
        if (agentId.HasValue) q = q.Where(p => p.AgentId == agentId);
        var list = await q.OrderBy(p => p.AppliedAt).Take(MaxRows + 1).ToListAsync();
        var rows = list.Take(MaxRows).Select(p => new Dictionary<string, object?>
        {
            ["number"] = p.PolicyNumber, ["customer"] = p.Customer?.FullName, ["type"] = p.InsurancePlan?.InsuranceType?.Name,
            ["plan"] = p.InsurancePlan?.Name, ["coverage"] = p.CoverageAmount, ["premium"] = p.AnnualPremium,
            ["frequency"] = p.PaymentFrequency.ToString(), ["status"] = p.Status.ToString(), ["agent"] = p.Agent?.FullName,
            ["applied"] = p.AppliedAt, ["start"] = p.StartDate, ["end"] = p.EndDate
        }).ToList();
        var byType = list.GroupBy(p => p.InsurancePlan?.InsuranceType?.Name ?? "-")
            .Select(g => new ReportBar(g.Key, g.Count(), g.Sum(p => p.CoverageAmount))).ToList();
        return new ReportResult("policies", title, start, end,
            new[] { Col("number", "Policy no."), Col("customer", "Customer"), Col("type", "Type"), Col("plan", "Plan"),
                Col("coverage", "Coverage", "money"), Col("premium", "Yearly premium", "money"), Col("frequency", "Pays"),
                Col("status", "Status", "status"), Col("agent", "Agent"), Col("applied", "Applied", "date"), Col("start", "Start", "date"),
                Col("end", "End", "date") },
            rows,
            new[] { new ReportTotal("Applications", list.Count, "number"),
                new ReportTotal("Approved / active", list.Count(p => p.Status is PolicyStatus.Approved or PolicyStatus.Active or PolicyStatus.Expired), "number"),
                new ReportTotal("Rejected", list.Count(p => p.Status == PolicyStatus.Rejected), "number"),
                new ReportTotal("Total coverage", list.Where(p => p.Status != PolicyStatus.Rejected).Sum(p => p.CoverageAmount), "money"),
                new ReportTotal("Yearly premium value", list.Where(p => p.Status != PolicyStatus.Rejected).Sum(p => p.AnnualPremium), "money") },
            byType, "Policies", "Coverage", list.Count > MaxRows);
    }

    private async Task<ReportResult> Premiums(DateTime start, DateTime endEx, DateTime end, string title, int? agentId)
    {
        var q = db.PremiumPayments.WithSummary().Where(p => p.Status == PremiumStatus.Paid && p.PaidAt >= start && p.PaidAt < endEx);
        if (agentId.HasValue) q = q.Where(p => p.Policy!.AgentId == agentId);
        var list = await q.OrderBy(p => p.PaidAt).Take(MaxRows + 1).ToListAsync();
        var rows = list.Take(MaxRows).Select(p => new Dictionary<string, object?>
        {
            ["receipt"] = p.ReceiptNumber, ["policy"] = p.Policy?.PolicyNumber, ["customer"] = p.Policy?.Customer?.FullName,
            ["installment"] = p.InstallmentNumber, ["amount"] = p.Amount, ["lateFee"] = p.LateFee, ["total"] = p.AmountPaid,
            ["method"] = p.Method?.ToString(), ["transaction"] = p.TransactionId, ["paidAt"] = p.PaidAt
        }).ToList();
        return new ReportResult("premiums", title, start, end,
            new[] { Col("receipt", "Receipt"), Col("policy", "Policy"), Col("customer", "Customer"), Col("installment", "Inst.", "number"),
                Col("amount", "Premium", "money"), Col("lateFee", "Late fee", "money"), Col("total", "Total paid", "money"),
                Col("method", "Method"), Col("transaction", "Transaction"), Col("paidAt", "Paid on", "datetime") },
            rows,
            new[] { new ReportTotal("Payments", list.Count, "number"), new ReportTotal("Premium collected", list.Sum(p => p.AmountPaid), "money"),
                new ReportTotal("Late fees", list.Sum(p => p.LateFee), "money") },
            ByMonth(list, p => p.PaidAt!.Value, p => p.AmountPaid, start, end), "Collected", null, list.Count > MaxRows);
    }

    private async Task<ReportResult> Payments(DateTime start, DateTime endEx, DateTime end, string title)
    {
        var now = DateTime.UtcNow;
        var list = await db.PremiumPayments.WithSummary()
            .Where(p => p.DueDate >= start && p.DueDate < endEx && p.Status != PremiumStatus.Cancelled)
            .OrderBy(p => p.DueDate).Take(MaxRows + 1).ToListAsync();
        var rows = list.Take(MaxRows).Select(p =>
        {
            var d = p.ToDto(now);
            return new Dictionary<string, object?>
            {
                ["invoice"] = d.InvoiceNumber, ["policy"] = d.PolicyNumber, ["customer"] = d.CustomerName, ["installment"] = d.InstallmentNumber,
                ["due"] = d.DueDate, ["amount"] = d.AmountDue, ["status"] = d.Status.ToString(), ["paid"] = d.AmountPaid, ["paidAt"] = d.PaidAt
            };
        }).ToList();
        var dto = list.Select(p => p.ToDto(now)).ToList();
        return new ReportResult("payments", title, start, end,
            new[] { Col("invoice", "Invoice"), Col("policy", "Policy"), Col("customer", "Customer"), Col("installment", "Inst.", "number"),
                Col("due", "Due date", "date"), Col("amount", "Amount due", "money"), Col("status", "Status", "status"),
                Col("paid", "Paid", "money"), Col("paidAt", "Paid on", "date") },
            rows,
            new[] { new ReportTotal("Instalments due", dto.Count, "number"),
                new ReportTotal("Paid", dto.Where(p => p.Status == PremiumStatus.Paid).Sum(p => p.AmountPaid), "money"),
                new ReportTotal("Unpaid (pending)", dto.Where(p => p.Status == PremiumStatus.Pending).Sum(p => p.AmountDue), "money"),
                new ReportTotal("Overdue", dto.Where(p => p.Status == PremiumStatus.Overdue).Sum(p => p.AmountDue), "money") },
            ByMonth(dto, p => p.DueDate, p => p.Status == PremiumStatus.Paid ? p.AmountPaid : 0, start, end,
                p => p.Status != PremiumStatus.Paid ? p.AmountDue : 0), "Paid", "Unpaid", list.Count > MaxRows);
    }

    private async Task<ReportResult> Claims(DateTime start, DateTime endEx, DateTime end, string title, bool decisionsOnly)
    {
        var q = db.Claims.WithSummary();
        q = decisionsOnly
            ? q.Where(c => c.DecidedAt >= start && c.DecidedAt < endEx && (c.Status == ClaimStatus.Approved || c.Status == ClaimStatus.Paid || c.Status == ClaimStatus.Rejected))
            : q.Where(c => c.SubmittedAt >= start && c.SubmittedAt < endEx);
        var list = await q.OrderBy(c => c.SubmittedAt).Take(MaxRows + 1).ToListAsync();
        var rows = list.Take(MaxRows).Select(c => new Dictionary<string, object?>
        {
            ["number"] = c.ClaimNumber, ["policy"] = c.Policy?.PolicyNumber, ["customer"] = c.Customer?.FullName, ["category"] = c.Category,
            ["incident"] = c.IncidentDate, ["claimed"] = c.ClaimAmount, ["approved"] = c.ApprovedAmount, ["status"] = c.Status.ToString(),
            ["officer"] = c.AssignedOfficer?.FullName, ["decidedBy"] = c.DecidedByRole, ["submitted"] = c.SubmittedAt, ["decided"] = c.DecidedAt,
            ["reason"] = c.Status == ClaimStatus.Rejected ? c.DecisionReason : null
        }).ToList();
        var chart = list.GroupBy(c => c.Status.ToString()).Select(g => new ReportBar(g.Key, g.Count(), g.Sum(c => c.ApprovedAmount ?? 0))).ToList();
        var cols = new List<ReportColumn> { Col("number", "Claim no."), Col("policy", "Policy"), Col("customer", "Customer"), Col("category", "Type"),
            Col("incident", "Incident", "date"), Col("claimed", "Claimed", "money"), Col("approved", "Approved", "money"),
            Col("status", "Status", "status"), Col("officer", "Officer"), Col("submitted", "Submitted", "date") };
        if (decisionsOnly) { cols.Add(Col("decidedBy", "Decided by")); cols.Add(Col("decided", "Decided", "date")); cols.Add(Col("reason", "Rejection reason")); }
        return new ReportResult(decisionsOnly ? "claim-decisions" : "claims", title, start, end, cols, rows,
            new[] { new ReportTotal("Claims", list.Count, "number"), new ReportTotal("Amount claimed", list.Sum(c => c.ClaimAmount), "money"),
                new ReportTotal("Approved", list.Count(c => c.Status is ClaimStatus.Approved or ClaimStatus.Paid), "number"),
                new ReportTotal("Rejected", list.Count(c => c.Status == ClaimStatus.Rejected), "number"),
                new ReportTotal("Amount approved", list.Sum(c => c.ApprovedAmount ?? 0), "money") },
            chart, "Claims", "Approved amount", list.Count > MaxRows);
    }

    private async Task<ReportResult> Agents(DateTime start, DateTime endEx, DateTime end, string title)
    {
        var agents = await db.Agents.Include(a => a.User).OrderBy(a => a.FullName).ToListAsync();
        var sold = await db.Policies.Where(p => p.AgentId != null && p.ActivatedAt >= start && p.ActivatedAt < endEx)
            .GroupBy(p => p.AgentId!.Value).Select(g => new { g.Key, Count = g.Count(), Coverage = g.Sum(p => p.CoverageAmount) })
            .ToDictionaryAsync(x => x.Key);
        var premiums = await db.PremiumPayments.Where(p => p.Status == PremiumStatus.Paid && p.PaidAt >= start && p.PaidAt < endEx && p.Policy!.AgentId != null)
            .GroupBy(p => p.Policy!.AgentId!.Value).Select(g => new { g.Key, Sum = g.Sum(p => p.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
        var commissions = await db.Commissions.Where(c => c.CreatedAt >= start && c.CreatedAt < endEx && c.Status != CommissionStatus.Cancelled)
            .GroupBy(c => c.AgentId).Select(g => new { g.Key, Sum = g.Sum(c => c.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
        var customers = await db.Customers.Where(c => c.AgentId != null).GroupBy(c => c.AgentId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);

        var rows = agents.Select(a => new Dictionary<string, object?>
        {
            ["code"] = a.AgentCode, ["name"] = a.FullName, ["region"] = a.Region, ["status"] = a.Status.ToString(),
            ["customers"] = customers.GetValueOrDefault(a.Id), ["sold"] = sold.TryGetValue(a.Id, out var s) ? s.Count : 0,
            ["coverage"] = sold.TryGetValue(a.Id, out var s2) ? s2.Coverage : 0m, ["premium"] = premiums.GetValueOrDefault(a.Id),
            ["rate"] = a.CommissionRatePercent, ["commission"] = commissions.GetValueOrDefault(a.Id)
        }).ToList();
        return new ReportResult("agents", title, start, end,
            new[] { Col("code", "Agent no."), Col("name", "Name"), Col("region", "Region"), Col("status", "Status", "status"),
                Col("customers", "Customers", "number"), Col("sold", "Policies sold", "number"), Col("coverage", "Coverage sold", "money"),
                Col("premium", "Premium collected", "money"), Col("rate", "Rate %", "number"), Col("commission", "Commission", "money") },
            rows,
            new[] { new ReportTotal("Agents", agents.Count, "number"), new ReportTotal("Policies sold", sold.Values.Sum(x => x.Count), "number"),
                new ReportTotal("Premium collected", premiums.Values.Sum(), "money"), new ReportTotal("Commission", commissions.Values.Sum(), "money") },
            agents.Select(a => new ReportBar(a.FullName, premiums.GetValueOrDefault(a.Id), commissions.GetValueOrDefault(a.Id))).ToList(),
            "Premium collected", "Commission", false);
    }

    private async Task<ReportResult> Commissions(DateTime start, DateTime endEx, DateTime end, string title, int? agentId)
    {
        var q = db.Commissions.WithSummary().Where(c => c.CreatedAt >= start && c.CreatedAt < endEx);
        if (agentId.HasValue) q = q.Where(c => c.AgentId == agentId);
        var list = await q.OrderBy(c => c.CreatedAt).Take(MaxRows + 1).ToListAsync();
        var rows = list.Take(MaxRows).Select(c => new Dictionary<string, object?>
        {
            ["agent"] = c.Agent?.FullName, ["policy"] = c.Policy?.PolicyNumber, ["customer"] = c.Policy?.Customer?.FullName,
            ["installment"] = c.PremiumPayment?.InstallmentNumber, ["premium"] = c.PremiumAmount, ["rate"] = c.RatePercent,
            ["amount"] = c.Amount, ["status"] = c.Status.ToString(), ["created"] = c.CreatedAt, ["paidAt"] = c.PaidAt
        }).ToList();
        return new ReportResult("commissions", title, start, end,
            new[] { Col("agent", "Agent"), Col("policy", "Policy"), Col("customer", "Customer"), Col("installment", "Inst.", "number"),
                Col("premium", "Premium", "money"), Col("rate", "Rate %", "number"), Col("amount", "Commission", "money"),
                Col("status", "Status", "status"), Col("created", "Earned", "date"), Col("paidAt", "Paid", "date") },
            rows,
            new[] { new ReportTotal("Commission earned", list.Where(c => c.Status != CommissionStatus.Cancelled).Sum(c => c.Amount), "money"),
                new ReportTotal("Paid", list.Where(c => c.Status == CommissionStatus.Paid).Sum(c => c.Amount), "money"),
                new ReportTotal("Pending", list.Where(c => c.Status == CommissionStatus.Pending).Sum(c => c.Amount), "money") },
            ByMonth(list, c => c.CreatedAt, c => c.Amount, start, end), "Commission", null, list.Count > MaxRows);
    }

    private async Task<ReportResult> Revenue(DateTime start, DateTime endEx, DateTime end, string title, bool yearly)
    {
        if (yearly) { start = new DateTime(start.Year, 1, 1); endEx = new DateTime(end.Year + 1, 1, 1); }
        var premiums = await db.PremiumPayments.Where(p => p.Status == PremiumStatus.Paid && p.PaidAt >= start && p.PaidAt < endEx)
            .Select(p => new { At = p.PaidAt!.Value, p.AmountPaid }).ToListAsync();
        var payouts = await db.ClaimPayments.Where(p => p.Status == ClaimPaymentStatus.Paid && p.PaidAt >= start && p.PaidAt < endEx)
            .Select(p => new { At = p.PaidAt!.Value, p.Amount }).ToListAsync();
        var commissions = await db.Commissions.Where(c => c.Status != CommissionStatus.Cancelled && c.CreatedAt >= start && c.CreatedAt < endEx)
            .Select(c => new { At = c.CreatedAt, c.Amount }).ToListAsync();

        var periods = new List<(string Label, DateTime From, DateTime To)>();
        if (yearly)
            for (var y = start.Year; y <= end.Year; y++) periods.Add((y.ToString(), new DateTime(y, 1, 1), new DateTime(y + 1, 1, 1)));
        else
            for (var m = new DateTime(start.Year, start.Month, 1); m < endEx && periods.Count < 120; m = m.AddMonths(1))
                periods.Add((m.ToString("MMM yyyy"), m, m.AddMonths(1)));

        var rows = periods.Select(p =>
        {
            var income = premiums.Where(x => x.At >= p.From && x.At < p.To).Sum(x => x.AmountPaid);
            var claimsPaid = payouts.Where(x => x.At >= p.From && x.At < p.To).Sum(x => x.Amount);
            var comm = commissions.Where(x => x.At >= p.From && x.At < p.To).Sum(x => x.Amount);
            return new Dictionary<string, object?>
            {
                ["period"] = p.Label, ["premiums"] = income, ["claims"] = claimsPaid, ["commissions"] = comm, ["net"] = income - claimsPaid - comm,
                ["count"] = premiums.Count(x => x.At >= p.From && x.At < p.To)
            };
        }).ToList();
        var totalIn = premiums.Sum(x => x.AmountPaid);
        var totalClaims = payouts.Sum(x => x.Amount);
        var totalComm = commissions.Sum(x => x.Amount);
        return new ReportResult(yearly ? "revenue-yearly" : "revenue-monthly", title, start, endEx.AddDays(-1),
            new[] { Col("period", yearly ? "Year" : "Month"), Col("count", "Premium payments", "number"), Col("premiums", "Premium income", "money"),
                Col("claims", "Claims paid", "money"), Col("commissions", "Commissions", "money"), Col("net", "Net", "money") },
            rows,
            new[] { new ReportTotal("Premium income", totalIn, "money"), new ReportTotal("Claims paid", totalClaims, "money"),
                new ReportTotal("Commissions", totalComm, "money"), new ReportTotal("Net", totalIn - totalClaims - totalComm, "money"),
                new ReportTotal("Loss ratio %", totalIn == 0 ? 0 : Math.Round(totalClaims * 100m / totalIn, 1), "number") },
            rows.Select(r => new ReportBar((string)r["period"]!, (decimal)r["premiums"]!, (decimal)r["claims"]!)).ToList(),
            "Premium income", "Claims paid", false);
    }
}
