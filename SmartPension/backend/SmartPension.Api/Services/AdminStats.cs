using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>Paged lists and staff summaries shared by the admin, agent and officer endpoints.</summary>
public static class AdminStats
{
    private static (int Skip, int Take) Paging(PageQuery q) => ((q.Page - 1) * q.PageSize, q.PageSize);

    private static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) && Enum.TryParse<TEnum>(value, true, out var v) ? v : null;

    // ---------------- Staff summaries ----------------
    public static async Task<AgentDto> AgentDtoAsync(AppDbContext db, Agent a) => (await AgentDtosAsync(db, new List<Agent> { a })).First();

    public static async Task<List<AgentDto>> AgentDtosAsync(AppDbContext db, List<Agent> agents)
    {
        var ids = agents.Select(a => a.Id).ToList();
        var userIds = agents.Select(a => a.UserId).ToList();
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).Select(u => new { u.Id, u.Email, u.IsActive }).ToDictionaryAsync(u => u.Id);
        var customers = await db.Customers.Where(c => c.AgentId != null && ids.Contains(c.AgentId.Value))
            .GroupBy(c => c.AgentId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var policies = await db.Policies.Where(p => p.AgentId != null && ids.Contains(p.AgentId.Value))
            .GroupBy(p => p.AgentId!.Value).Select(g => new { g.Key, Total = g.Count(), Active = g.Count(p => p.Status == PolicyStatus.Active) })
            .ToDictionaryAsync(x => x.Key);
        var premiums = await db.PremiumPayments.Where(p => p.Status == PremiumStatus.Paid && p.Policy!.AgentId != null && ids.Contains(p.Policy.AgentId.Value))
            .GroupBy(p => p.Policy!.AgentId!.Value).Select(g => new { g.Key, Sum = g.Sum(p => p.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
        var commissions = await db.Commissions.Where(c => ids.Contains(c.AgentId) && c.Status != CommissionStatus.Cancelled)
            .GroupBy(c => c.AgentId).Select(g => new { g.Key, Earned = g.Sum(c => c.Amount), Pending = g.Sum(c => c.Status == CommissionStatus.Pending ? c.Amount : 0m) })
            .ToDictionaryAsync(x => x.Key);

        return agents.Select(a =>
        {
            users.TryGetValue(a.UserId, out var u);
            policies.TryGetValue(a.Id, out var p);
            commissions.TryGetValue(a.Id, out var c);
            return new AgentDto(a.Id, a.AgentCode, a.UserId, a.FullName, u?.Email ?? string.Empty, a.Phone, a.Region, a.LicenseNumber,
                a.CommissionRatePercent, a.Status, u?.IsActive ?? false, a.JoinedAt, customers.GetValueOrDefault(a.Id), p?.Total ?? 0,
                p?.Active ?? 0, premiums.GetValueOrDefault(a.Id), c?.Earned ?? 0, c?.Pending ?? 0);
        }).ToList();
    }

    public static async Task<ClaimOfficerDto> OfficerDtoAsync(AppDbContext db, ClaimOfficer o)
    {
        var u = await db.Users.Where(x => x.Id == o.UserId).Select(x => new { x.Email, x.IsActive }).FirstOrDefaultAsync();
        var open = await db.Claims.CountAsync(c => c.AssignedOfficerId == o.Id && (c.Status == ClaimStatus.UnderReview || c.Status == ClaimStatus.Recommended));
        var decided = await db.Claims.CountAsync(c => c.DecidedById == o.UserId);
        return new ClaimOfficerDto(o.Id, o.OfficerCode, o.UserId, o.FullName, u?.Email ?? string.Empty, o.Phone, o.Department,
            o.ApprovalLimit, o.Status, u?.IsActive ?? false, o.JoinedAt, open, decided);
    }

    // ---------------- Customers ----------------
    public static async Task<PagedResult<AdminCustomerItem>> CustomerPageAsync(AppDbContext db, PageQuery q, int? agentId, string? kyc = null)
    {
        var query = db.Customers.AsQueryable();
        if (agentId.HasValue) query = query.Where(c => c.AgentId == agentId);
        if (ParseEnum<AccountStatus>(q.Status) is { } st) query = query.Where(c => c.Status == st);
        if (ParseEnum<VerificationStatus>(kyc) is { } ks) query = query.Where(c => c.KycStatus == ks);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(c => c.FullName.Contains(s) || c.Phone.Contains(s) || c.NidNumber == s
                || (c.CustomerCode != null && c.CustomerCode.Contains(s)) || c.User!.Email!.Contains(s));
        }
        query = q.SortBy switch
        {
            "name" => q.SortDesc ? query.OrderByDescending(c => c.FullName) : query.OrderBy(c => c.FullName),
            _ => q.SortDesc ? query.OrderByDescending(c => c.CreatedAt) : query.OrderBy(c => c.CreatedAt)
        };
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.Skip(skip).Take(take).Select(c => new AdminCustomerItem(
            c.Id, c.CustomerCode, c.FullName, c.User!.Email ?? string.Empty, c.Phone, c.NidNumber, c.Status, c.KycStatus, c.User.IsActive,
            c.AgentId, c.Agent != null ? c.Agent.FullName : null, c.Policies.Count(), c.Policies.Count(p => p.Status == PolicyStatus.Active),
            c.CreatedAt)).ToListAsync();
        // Mask the NID after the query (the database only returns it to build the mask).
        items = items.Select(i => i with { NidMasked = Mask.Tail(i.NidMasked, 3) }).ToList();
        return new PagedResult<AdminCustomerItem>(items, total, q.Page, q.PageSize);
    }

    public static async Task<AdminCustomerDetailDto> CustomerDetailAsync(AppDbContext db, int id, Func<Customer, bool>? guard = null)
    {
        var c = await db.Customers.Include(x => x.Agent).FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        if (guard != null && !guard(c)) throw new AppException("Customer not found.", 404);
        var user = await db.Users.Where(u => u.Id == c.UserId).Select(u => new { u.Email, u.EmailConfirmed, u.IsActive, u.LastLoginAt }).FirstAsync();
        var now = DateTime.UtcNow;
        var policies = await db.Policies.WithSummary().Where(p => p.CustomerId == id).OrderByDescending(p => p.AppliedAt).ToListAsync();
        var claims = await db.Claims.WithSummary().Where(x => x.CustomerId == id).OrderByDescending(x => x.SubmittedAt).ToListAsync();
        var banks = await db.BankAccounts.Where(b => b.CustomerId == id && !b.IsDeleted).ToListAsync();
        var nominees = await db.Nominees.Where(n => n.CustomerId == id).OrderBy(n => n.IsDeleted).ThenBy(n => n.CreatedAt).ToListAsync();
        var premiums = await db.PremiumPayments.WithSummary().Where(p => p.Policy!.CustomerId == id)
            .OrderByDescending(p => p.DueDate).Take(12).ToListAsync();
        var paid = await db.PremiumPayments.Where(p => p.Policy!.CustomerId == id && p.Status == PremiumStatus.Paid).SumAsync(p => (decimal?)p.AmountPaid) ?? 0;
        var received = await db.ClaimPayments.Where(p => p.Claim!.CustomerId == id && p.Status == ClaimPaymentStatus.Paid).SumAsync(p => (decimal?)p.Amount) ?? 0;
        var complaints = await db.Complaints.CountAsync(x => x.CustomerId == id);
        var logins = await db.AuditLogs.Where(a => a.UserId == c.UserId && a.Action.StartsWith("Auth.")).OrderByDescending(a => a.CreatedAt).Take(15)
            .Select(a => new LoginHistoryItem(a.Action, a.IpAddress, a.UserAgent, a.CreatedAt)).ToListAsync();
        return new AdminCustomerDetailDto(c.ToProfileDto(user.Email ?? string.Empty, user.EmailConfirmed), user.IsActive, user.LastLoginAt,
            policies.Select(p => p.ToSummary()).ToList(), claims.Select(x => x.ToSummary()).ToList(), banks.Select(b => b.ToDto()).ToList(),
            nominees.Select(n => n.ToDto()).ToList(), premiums.Select(p => p.ToDto(now)).ToList(), paid, received, complaints, logins, c.UserId);
    }

    // ---------------- Policies ----------------
    /// <summary>status: any PolicyStatus, or "renewal" (active and ending within 60 days).</summary>
    public static async Task<PagedResult<PolicySummaryDto>> PolicyPageAsync(AppDbContext db, PageQuery q, int? agentId = null,
        string? typeCode = null, int? customerId = null)
    {
        var query = db.Policies.WithSummary();
        if (agentId.HasValue) query = query.Where(p => p.AgentId == agentId || p.Customer!.AgentId == agentId);
        if (customerId.HasValue) query = query.Where(p => p.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(typeCode)) query = query.Where(p => p.InsurancePlan!.InsuranceType!.Code == typeCode);
        if (q.Status == "renewal")
        {
            var limit = DateTime.UtcNow.Date.AddDays(60);
            query = query.Where(p => p.Status == PolicyStatus.Active && !p.IsRenewed && p.EndDate <= limit);
        }
        else if (ParseEnum<PolicyStatus>(q.Status) is { } st) query = query.Where(p => p.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(p => (p.PolicyNumber != null && p.PolicyNumber.Contains(s)) || p.Customer!.FullName.Contains(s)
                || (p.Customer.CustomerCode != null && p.Customer.CustomerCode.Contains(s)) || p.InsurancePlan!.Name.Contains(s));
        }
        query = q.SortBy switch
        {
            "coverage" => q.SortDesc ? query.OrderByDescending(p => p.CoverageAmount) : query.OrderBy(p => p.CoverageAmount),
            "end" => q.SortDesc ? query.OrderByDescending(p => p.EndDate) : query.OrderBy(p => p.EndDate),
            _ => q.SortDesc ? query.OrderByDescending(p => p.AppliedAt) : query.OrderBy(p => p.AppliedAt)
        };
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.Skip(skip).Take(take).ToListAsync();
        return new PagedResult<PolicySummaryDto>(items.Select(p => p.ToSummary()).ToList(), total, q.Page, q.PageSize);
    }

    // ---------------- Premiums ----------------
    /// <summary>status: open (pending + overdue on live policies), Pending, Paid, Overdue, Cancelled or empty.</summary>
    public static async Task<PagedResult<PremiumDto>> PremiumPageAsync(AppDbContext db, PageQuery q, DateTime? from, DateTime? to, int? agentId)
    {
        var query = db.PremiumPayments.WithSummary();
        if (agentId.HasValue) query = query.Where(p => p.Policy!.AgentId == agentId);
        var status = q.Status;
        if (string.Equals(status, "open", StringComparison.OrdinalIgnoreCase))
            query = query.Where(p => (p.Status == PremiumStatus.Pending || p.Status == PremiumStatus.Overdue)
                && (p.Policy!.Status == PolicyStatus.Active || p.Policy.Status == PolicyStatus.Approved || p.Policy.Status == PolicyStatus.Lapsed));
        else if (ParseEnum<PremiumStatus>(status) is { } st) query = query.Where(p => p.Status == st);
        var paidView = string.Equals(status, nameof(PremiumStatus.Paid), StringComparison.OrdinalIgnoreCase);
        if (from.HasValue) query = paidView ? query.Where(p => p.PaidAt >= from.Value.Date) : query.Where(p => p.DueDate >= from.Value.Date);
        if (to.HasValue) query = paidView ? query.Where(p => p.PaidAt < to.Value.Date.AddDays(1)) : query.Where(p => p.DueDate < to.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(p => (p.Policy!.PolicyNumber != null && p.Policy.PolicyNumber.Contains(s)) || p.Policy!.Customer!.FullName.Contains(s)
                || (p.InvoiceNumber != null && p.InvoiceNumber.Contains(s)) || (p.ReceiptNumber != null && p.ReceiptNumber.Contains(s))
                || (p.TransactionId != null && p.TransactionId.Contains(s)));
        }
        query = paidView ? query.OrderByDescending(p => p.PaidAt) : query.OrderBy(p => p.DueDate).ThenBy(p => p.Id);
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var now = DateTime.UtcNow;
        var items = await query.Skip(skip).Take(take).ToListAsync();
        return new PagedResult<PremiumDto>(items.Select(p => p.ToDto(now)).ToList(), total, q.Page, q.PageSize);
    }

    // ---------------- Claims ----------------
    /// <summary>status: any ClaimStatus or "open" (submitted, under review, recommended).</summary>
    public static async Task<PagedResult<ClaimSummaryDto>> ClaimPageAsync(AppDbContext db, PageQuery q, int? officerId, bool unassignedOnly)
    {
        var query = db.Claims.WithSummary();
        if (officerId.HasValue) query = query.Where(c => c.AssignedOfficerId == officerId);
        if (unassignedOnly) query = query.Where(c => c.AssignedOfficerId == null && c.Status == ClaimStatus.Submitted);
        if (string.Equals(q.Status, "open", StringComparison.OrdinalIgnoreCase))
            query = query.Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.UnderReview || c.Status == ClaimStatus.Recommended);
        else if (ParseEnum<ClaimStatus>(q.Status) is { } st) query = query.Where(c => c.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(c => (c.ClaimNumber != null && c.ClaimNumber.Contains(s)) || c.Customer!.FullName.Contains(s)
                || (c.Policy!.PolicyNumber != null && c.Policy.PolicyNumber.Contains(s)) || c.Category.Contains(s));
        }
        query = q.SortBy switch
        {
            "amount" => q.SortDesc ? query.OrderByDescending(c => c.ClaimAmount) : query.OrderBy(c => c.ClaimAmount),
            _ => q.SortDesc ? query.OrderByDescending(c => c.SubmittedAt) : query.OrderBy(c => c.SubmittedAt)
        };
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.Skip(skip).Take(take).ToListAsync();
        return new PagedResult<ClaimSummaryDto>(items.Select(c => c.ToSummary()).ToList(), total, q.Page, q.PageSize);
    }

    // ---------------- Commissions ----------------
    public static async Task<PagedResult<CommissionDto>> CommissionPageAsync(AppDbContext db, PageQuery q, int? agentId)
    {
        var query = db.Commissions.WithSummary();
        if (agentId.HasValue) query = query.Where(c => c.AgentId == agentId);
        if (ParseEnum<CommissionStatus>(q.Status) is { } st) query = query.Where(c => c.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(c => c.Agent!.FullName.Contains(s) || (c.Policy!.PolicyNumber != null && c.Policy.PolicyNumber.Contains(s))
                || c.Policy!.Customer!.FullName.Contains(s));
        }
        query = query.OrderByDescending(c => c.CreatedAt);
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.Skip(skip).Take(take).ToListAsync();
        return new PagedResult<CommissionDto>(items.Select(c => c.ToDto()).ToList(), total, q.Page, q.PageSize);
    }
}
