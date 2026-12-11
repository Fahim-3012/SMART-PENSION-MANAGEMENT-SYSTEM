using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

/// <summary>CSV export shared by every report endpoint (UTF-8 with BOM, formula-injection safe).</summary>
public static class ReportExport
{
    public static byte[] Csv(ReportResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", r.Columns.Select(c => Escape(c.Label))));
        foreach (var row in r.Rows)
            sb.AppendLine(string.Join(",", r.Columns.Select(c => Escape(row.TryGetValue(c.Key, out var v) ? Raw(v, c.Kind) : ""))));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string Raw(object? v, string kind) => v switch
    {
        null => "",
        DateTime d => kind == "datetime" ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal m => m.ToString(CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? ""
    };

    private static string Escape(string? v)
    {
        if (string.IsNullOrEmpty(v)) return string.Empty;
        if ("=+-@".Contains(v[0]) && !decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out _)) v = "'" + v;
        return $"\"{v.Replace("\"", "\"\"")}\"";
    }
}

/// <summary>Creates customer accounts on behalf of staff (agent or admin). The customer sets a password from an email link.</summary>
public class CustomerAccountService(AppDbContext db, UserManager<ApplicationUser> users, EmailService email, AuditService audit,
    NotificationService notify)
{
    public async Task<Customer> CreateAsync(StaffCreateCustomerRequest req, int? agentId)
    {
        var emailAddress = req.Email.Trim().ToLowerInvariant();
        var dob = req.DateOfBirth!.Value.Date;
        if (PremiumCalculator.AgeOn(dob, DateTime.UtcNow) is < 18 or > 100) throw new AppException("The customer must be at least 18 years old.");
        if (await users.FindByEmailAsync(emailAddress) != null) throw new AppException("An account with this email already exists.");
        if (await db.Customers.AnyAsync(c => c.NidNumber == req.NidNumber)) throw new AppException("A customer with this NID already exists.");
        if (await db.Customers.AnyAsync(c => c.Phone == req.Phone)) throw new AppException("This mobile number is already used by another customer.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var user = new ApplicationUser { UserName = emailAddress, Email = emailAddress, FullName = req.FullName.Trim(), PhoneNumber = req.Phone };
        // Random strong password: the customer chooses their own from the emailed link.
        var created = await users.CreateAsync(user, $"Tmp-{Guid.NewGuid():N}a1");
        if (!created.Succeeded) throw new AppException(string.Join(" ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, Roles.Customer);
        var customer = new Customer
        {
            UserId = user.Id, FullName = user.FullName, NidNumber = req.NidNumber, DateOfBirth = dob, Gender = req.Gender!.Value,
            Phone = req.Phone, Address = req.Address.Trim(), Occupation = req.Occupation.Trim(), MonthlyIncome = req.MonthlyIncome,
            AgentId = agentId, Status = AccountStatus.Active
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        customer.CustomerCode = Numbering.Code("CUS", customer.Id);
        notify.Notify(user.Id, "Welcome to Smart Pension", $"Your customer number is {customer.CustomerCode}. Please verify your identity to get started.",
            "স্মার্ট পেনশনে স্বাগতম", $"আপনার গ্রাহক নম্বর {customer.CustomerCode}। শুরু করতে পরিচয় যাচাই করুন।", "success", "/app/dashboard");
        audit.Log("Customer.CreatedByStaff", nameof(Customer), customer.Id.ToString(), $"{customer.CustomerCode} agent {agentId?.ToString() ?? "-"}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = $"{email.Settings.FrontendUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(emailAddress)}&token={Uri.EscapeDataString(token)}&welcome=1";
        try
        {
            await email.SendAsync(emailAddress, "Your Smart Pension account",
                $"Dear {user.FullName},\n\nAn account was created for you (customer number {customer.CustomerCode}).\nSet your password here:\n{link}\n\nSmart Pension");
        }
        catch (Exception) { /* the customer can still use "Forgot password" */ }
        return customer;
    }
}

[Route("api/agent")]
[Authorize(Policy = Policies.AgentOnly)]
public class AgentController : AgentControllerBase
{
    private readonly PolicyService _policies;
    private readonly DetailBuilder _details;
    private readonly ReportService _reports;
    private readonly PdfService _pdf;
    private readonly CustomerAccountService _accounts;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AgentController(AppDbContext db, PolicyService policies, DetailBuilder details, ReportService reports, PdfService pdf,
        CustomerAccountService accounts, AuditService audit, NotificationService notify) : base(db)
    {
        _policies = policies; _details = details; _reports = reports; _pdf = pdf; _accounts = accounts; _audit = audit; _notify = notify;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<AgentDashboardDto>> Dashboard()
    {
        var agent = await GetAgentAsync();
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var chartStart = monthStart.AddMonths(-11);
        var dto = await AdminStats.AgentDtoAsync(Db, agent);

        var premiums = await Db.PremiumPayments.Where(p => p.Policy!.AgentId == agent.Id && p.Status == PremiumStatus.Paid && p.PaidAt >= chartStart)
            .Select(p => new { At = p.PaidAt!.Value, p.Amount }).ToListAsync();
        var commissions = await Db.Commissions.Where(c => c.AgentId == agent.Id && c.Status != CommissionStatus.Cancelled && c.CreatedAt >= chartStart)
            .Select(c => new { c.CreatedAt, c.Amount }).ToListAsync();
        var sold = await Db.Policies.Where(p => p.AgentId == agent.Id && p.ActivatedAt >= chartStart).Select(p => p.ActivatedAt!.Value).ToListAsync();
        var chart = Enumerable.Range(0, 12).Select(i =>
        {
            var m = chartStart.AddMonths(i);
            return new AgentChartPoint(m.ToString("MMM yy", CultureInfo.InvariantCulture), m.Year, m.Month,
                premiums.Where(x => x.At.Year == m.Year && x.At.Month == m.Month).Sum(x => x.Amount),
                commissions.Where(x => x.CreatedAt.Year == m.Year && x.CreatedAt.Month == m.Month).Sum(x => x.Amount),
                sold.Count(x => x.Year == m.Year && x.Month == m.Month));
        }).ToList();

        var recent = await Db.Policies.WithSummary().Where(p => p.AgentId == agent.Id).OrderByDescending(p => p.AppliedAt).Take(6).ToListAsync();
        var renewals = await Db.Policies.WithSummary()
            .Where(p => p.AgentId == agent.Id && p.Status == PolicyStatus.Active && !p.IsRenewed && p.EndDate <= now.Date.AddDays(60))
            .OrderBy(p => p.EndDate).Take(6).ToListAsync();
        var overdue = await Db.PremiumPayments.WithSummary().Where(p => p.Policy!.AgentId == agent.Id && p.Status == PremiumStatus.Overdue)
            .OrderBy(p => p.DueDate).Take(8).ToListAsync();

        return Ok(new AgentDashboardDto(dto,
            await Db.Policies.CountAsync(p => p.AgentId == agent.Id && p.Status == PolicyStatus.Pending),
            premiums.Where(x => x.At >= monthStart).Sum(x => x.Amount),
            commissions.Where(x => x.CreatedAt >= monthStart).Sum(x => x.Amount),
            await Db.Commissions.Where(c => c.AgentId == agent.Id && c.Status == CommissionStatus.Paid).SumAsync(c => (decimal?)c.Amount) ?? 0,
            sold.Count(x => x >= monthStart), chart, recent.Select(p => p.ToSummary()).ToList(),
            renewals.Select(p => p.ToSummary()).ToList(), overdue.Select(p => p.ToDto(now)).ToList()));
    }

    [HttpGet("customers")]
    public async Task<ActionResult<PagedResult<AdminCustomerItem>>> ListCustomers([FromQuery] PageQuery q)
    {
        var agent = await GetAgentAsync();
        return Ok(await AdminStats.CustomerPageAsync(Db, q, agent.Id));
    }

    [HttpGet("customers/{id:int}")]
    public async Task<ActionResult<AdminCustomerDetailDto>> GetCustomer(int id)
    {
        var agent = await GetAgentAsync();
        var detail = await AdminStats.CustomerDetailAsync(Db, id, c => c.AgentId == agent.Id);
        // Agents do not see bank, nominee or sign-in details.
        return Ok(detail with { BankAccounts = Array.Empty<BankAccountDto>(), Nominees = Array.Empty<NomineeDto>(), LoginHistory = Array.Empty<LoginHistoryItem>(), UserId = string.Empty });
    }

    [HttpPost("customers")]
    public async Task<ActionResult<AdminCustomerItem>> CreateCustomer(StaffCreateCustomerRequest req)
    {
        var agent = await GetAgentAsync();
        var customer = await _accounts.CreateAsync(req, agent.Id);
        var page = await AdminStats.CustomerPageAsync(Db, new PageQuery { Search = customer.CustomerCode, PageSize = 1 }, agent.Id);
        return Ok(page.Items.First());
    }

    [HttpPut("customers/{id:int}")]
    public async Task<ActionResult<MessageResponse>> UpdateCustomer(int id, AgentUpdateCustomerRequest req)
    {
        var agent = await GetAgentAsync();
        var c = await Db.Customers.FirstOrDefaultAsync(x => x.Id == id && x.AgentId == agent.Id) ?? throw new AppException("Customer not found.", 404);
        if (req.Phone != c.Phone && await Db.Customers.AnyAsync(x => x.Phone == req.Phone && x.Id != id))
            return ValidationField(nameof(req.Phone), "This mobile number is already used by another customer.");
        c.Phone = req.Phone; c.Address = req.Address.Trim(); c.Occupation = req.Occupation.Trim(); c.MonthlyIncome = req.MonthlyIncome;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Customer.UpdatedByAgent", nameof(Customer), id.ToString(), agent.AgentCode);
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Customer details updated."));
    }

    [HttpGet("policies")]
    public async Task<ActionResult<PagedResult<PolicySummaryDto>>> ListPolicies([FromQuery] PageQuery q)
    {
        var agent = await GetAgentAsync();
        return Ok(await AdminStats.PolicyPageAsync(Db, q, agentId: agent.Id));
    }

    [HttpGet("policies/{id:int}")]
    public async Task<ActionResult<PolicyDetailDto>> GetPolicy(int id)
    {
        var agent = await GetAgentAsync();
        return Ok(await _details.PolicyAsync(id, p => p.AgentId == agent.Id || p.Customer!.AgentId == agent.Id));
    }

    /// <summary>Submits an application on behalf of one of the agent's customers.</summary>
    [HttpPost("policies")]
    public async Task<ActionResult<PolicySummaryDto>> Apply(AgentApplyPolicyRequest req)
    {
        var agent = await GetAgentAsync();
        var customer = await Db.Customers.FirstOrDefaultAsync(c => c.Id == req.CustomerId && c.AgentId == agent.Id)
            ?? throw new AppException("Customer not found among your customers.", 404);
        var policy = await _policies.ApplyAsync(customer, req, CurrentUserId, agent.Id);
        await _notify.FlushEmailsAsync();
        var loaded = await Db.Policies.WithSummary().FirstAsync(p => p.Id == policy.Id);
        return Ok(loaded.ToSummary());
    }

    [HttpGet("premiums")]
    public async Task<ActionResult<PagedResult<PremiumDto>>> ListPremiums([FromQuery] PageQuery q)
    {
        var agent = await GetAgentAsync();
        return Ok(await AdminStats.PremiumPageAsync(Db, q, null, null, agent.Id));
    }

    [HttpGet("commissions")]
    public async Task<ActionResult<PagedResult<CommissionDto>>> ListCommissions([FromQuery] PageQuery q)
    {
        var agent = await GetAgentAsync();
        return Ok(await AdminStats.CommissionPageAsync(Db, q, agent.Id));
    }

    [HttpGet("reports/{type}")]
    public async Task<ActionResult<ReportResult>> Report(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await BuildReport(type, from, to));

    [HttpGet("reports/{type}/pdf")]
    public async Task<IActionResult> ReportPdf(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var r = await BuildReport(type, from, to);
        return File(_pdf.Report(r), "application/pdf", $"{r.Type}-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.pdf");
    }

    [HttpGet("reports/{type}/csv")]
    public async Task<IActionResult> ReportCsv(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var r = await BuildReport(type, from, to);
        return File(ReportExport.Csv(r), "text/csv", $"{r.Type}-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.csv");
    }

    private async Task<ReportResult> BuildReport(string type, DateTime? from, DateTime? to)
    {
        var agent = await GetAgentAsync();
        if (!ReportService.AgentTypes.Contains(type)) throw new AppException("This report is not available for agents.", 403);
        return await _reports.BuildAsync(type, from, to, agent.Id);
    }
}

[Route("api/officer")]
[Authorize(Policy = Policies.ClaimOfficerOnly)]
public class OfficerController : OfficerControllerBase
{
    private readonly ClaimService _claims;
    private readonly DetailBuilder _details;
    private readonly ReportService _reports;
    private readonly PdfService _pdf;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public OfficerController(AppDbContext db, ClaimService claims, DetailBuilder details, ReportService reports, PdfService pdf,
        FileStorageService files, AuditService audit, NotificationService notify) : base(db)
    {
        _claims = claims; _details = details; _reports = reports; _pdf = pdf; _files = files; _audit = audit; _notify = notify;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<OfficerDashboardDto>> Dashboard()
    {
        var o = await GetOfficerAsync();
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var statusCounts = (await Db.Claims.GroupBy(c => c.Status).Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(c => c.ClaimAmount) }).ToListAsync())
            .Select(x => new NameCount(x.Key.ToString(), x.Count, x.Sum)).ToList();
        var queue = await Db.Claims.WithSummary()
            .Where(c => (c.AssignedOfficerId == null && c.Status == ClaimStatus.Submitted) || (c.AssignedOfficerId == o.Id && c.Status == ClaimStatus.UnderReview))
            .OrderBy(c => c.SubmittedAt).Take(10).ToListAsync();
        var decided = Db.Claims.Where(c => c.DecidedById == o.UserId && c.DecidedAt >= monthStart);
        return Ok(new OfficerDashboardDto(await AdminStats.OfficerDtoAsync(Db, o),
            await Db.Claims.CountAsync(c => c.AssignedOfficerId == null && c.Status == ClaimStatus.Submitted),
            await Db.Claims.CountAsync(c => c.AssignedOfficerId == o.Id && c.Status == ClaimStatus.UnderReview),
            await Db.Claims.CountAsync(c => c.AssignedOfficerId == o.Id && c.Status == ClaimStatus.Recommended),
            await decided.CountAsync(),
            await decided.Where(c => c.Status == ClaimStatus.Approved || c.Status == ClaimStatus.Paid).SumAsync(c => (decimal?)c.ApprovedAmount) ?? 0,
            statusCounts, queue.Select(c => c.ToSummary()).ToList()));
    }

    /// <summary>scope: queue (unassigned new claims), mine (assigned to me), all.</summary>
    [HttpGet("claims")]
    public async Task<ActionResult<PagedResult<ClaimSummaryDto>>> ListClaims([FromQuery] PageQuery q, [FromQuery] string scope = "mine")
    {
        var o = await GetOfficerAsync();
        int? officerId = scope == "mine" ? o.Id : null;
        return Ok(await AdminStats.ClaimPageAsync(Db, q, officerId, unassignedOnly: scope == "queue"));
    }

    [HttpGet("claims/{id:int}")]
    public async Task<ActionResult<ClaimDetailDto>> GetClaim(int id)
    {
        var o = await GetOfficerAsync();
        return Ok(await _details.ClaimAsync(id, null, o));
    }

    [HttpGet("claims/{id:int}/documents/{docId:int}")]
    public async Task<IActionResult> Document(int id, int docId)
    {
        await GetOfficerAsync();
        var doc = await Db.ClaimDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.ClaimId == id) ?? throw new AppException("Document not found.", 404);
        return StoredFile(_files, doc.FilePath, doc.ContentType, doc.FileName);
    }

    [HttpGet("policies/{id:int}")]
    public async Task<ActionResult<PolicyDetailDto>> GetPolicy(int id)
    {
        await GetOfficerAsync();
        return Ok(await _details.PolicyAsync(id));
    }

    [HttpPost("claims/{id:int}/take")]
    public async Task<ActionResult<MessageResponse>> Take(int id)
    {
        var o = await GetOfficerAsync();
        var c = await Db.Claims.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Claim not found.", 404);
        if (c.Status != ClaimStatus.Submitted) throw new AppException("Only new claims can be taken for review.");
        if (c.AssignedOfficerId != null && c.AssignedOfficerId != o.Id) throw new AppException("This claim is assigned to another officer.");
        c.AssignedOfficerId = o.Id;
        c.Status = ClaimStatus.UnderReview;
        c.ReviewStartedAt = DateTime.UtcNow;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Claim.ReviewStarted", "Claim", id.ToString(), $"{c.ClaimNumber} by {o.OfficerCode}");
        _notify.Notify(c.Customer!.UserId, "Claim under review", $"Claim {c.ClaimNumber} is now being reviewed by a claim officer.",
            "দাবি পর্যালোচনায়", $"দাবি {c.ClaimNumber} এখন একজন ক্লেইম অফিসার পর্যালোচনা করছেন।", "info", $"/app/claims/{id}");
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("The claim is assigned to you."));
    }

    [HttpPost("claims/{id:int}/review")]
    public async Task<ActionResult<MessageResponse>> Review(int id, ClaimReviewRequest req)
    {
        var c = await AssignedClaimAsync(id);
        c.CustomerVerified = req.CustomerVerified;
        c.PolicyVerified = req.PolicyVerified;
        c.DocumentsVerified = req.DocumentsVerified;
        c.OfficerNotes = string.IsNullOrWhiteSpace(req.Notes) ? c.OfficerNotes : req.Notes.Trim();
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Claim.Verified", "Claim", id.ToString(), $"customer {req.CustomerVerified}, policy {req.PolicyVerified}, documents {req.DocumentsVerified}");
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Review saved."));
    }

    [HttpPost("claims/{id:int}/recommend")]
    public async Task<ActionResult<MessageResponse>> Recommend(int id, ClaimRecommendRequest req)
    {
        var c = await AssignedClaimAsync(id);
        if (req.Recommendation == ClaimRecommendation.Approve)
        {
            if (!(c.CustomerVerified && c.PolicyVerified && c.DocumentsVerified))
                throw new AppException("Verify the customer, the policy and the documents before recommending approval.");
            var calc = await _claims.CalculateAsync(c);
            var amount = req.Amount ?? calc.Payable;
            if (amount <= 0 || amount > calc.Payable) throw new AppException($"The recommended amount must be between 1 and BDT {calc.Payable:N2}.");
            c.RecommendedAmount = Math.Round(amount, 2);
        }
        c.Recommendation = req.Recommendation;
        c.OfficerNotes = req.Notes.Trim();
        c.Status = ClaimStatus.Recommended;
        c.RecommendedAt = DateTime.UtcNow;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Claim.Recommended", "Claim", id.ToString(), $"{c.ClaimNumber}: {req.Recommendation} {c.RecommendedAmount:N2}");
        await _notify.NotifyAdminsAsync("Claim decision needed", $"{c.ClaimNumber}: officer recommends {req.Recommendation}.", $"/admin/claims/{id}");
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Recommendation sent to an administrator."));
    }

    /// <summary>Officers decide claims within their approval limit; larger claims must be recommended to an admin.</summary>
    [HttpPost("claims/{id:int}/decide")]
    public async Task<ActionResult<MessageResponse>> Decide(int id, ClaimDecisionRequest req)
    {
        var o = await GetOfficerAsync();
        var c = await AssignedClaimAsync(id);
        if (c.Status != ClaimStatus.UnderReview) throw new AppException("This claim is not under your review.");
        if (c.ClaimAmount > o.ApprovalLimit)
            throw new AppException($"Claims above your limit (BDT {o.ApprovalLimit:N2}) must be recommended to an administrator.");
        if (req.Approve && !(c.CustomerVerified && c.PolicyVerified && c.DocumentsVerified))
            throw new AppException("Verify the customer, the policy and the documents before approving.");
        if (req.Approve && req.Amount > o.ApprovalLimit) throw new AppException("The amount is above your approval limit.");
        await _claims.DecideAsync(c, req.Approve, req.Amount, req.Reason, CurrentUserId, Roles.ClaimOfficer);
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse(req.Approve ? "Claim approved. The payout is queued for the finance team." : "Claim rejected."));
    }

    [HttpGet("reports/{type}")]
    public async Task<ActionResult<ReportResult>> Report(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await BuildReport(type, from, to));

    [HttpGet("reports/{type}/pdf")]
    public async Task<IActionResult> ReportPdf(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var r = await BuildReport(type, from, to);
        return File(_pdf.Report(r), "application/pdf", $"{r.Type}-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.pdf");
    }

    [HttpGet("reports/{type}/csv")]
    public async Task<IActionResult> ReportCsv(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var r = await BuildReport(type, from, to);
        return File(ReportExport.Csv(r), "text/csv", $"{r.Type}-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.csv");
    }

    private async Task<ReportResult> BuildReport(string type, DateTime? from, DateTime? to)
    {
        await GetOfficerAsync();
        if (!ReportService.OfficerTypes.Contains(type)) throw new AppException("This report is not available for claim officers.", 403);
        return await _reports.BuildAsync(type, from, to);
    }

    private async Task<InsuranceClaim> AssignedClaimAsync(int id)
    {
        var o = await GetOfficerAsync();
        var c = await Db.Claims.Include(x => x.Customer).Include(x => x.Policy).ThenInclude(p => p!.InsurancePlan)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Claim not found.", 404);
        if (c.AssignedOfficerId != o.Id) throw new AppException("This claim is not assigned to you.", 403);
        if (c.Status != ClaimStatus.UnderReview) throw new AppException("This claim is no longer under review.");
        return c;
    }
}
