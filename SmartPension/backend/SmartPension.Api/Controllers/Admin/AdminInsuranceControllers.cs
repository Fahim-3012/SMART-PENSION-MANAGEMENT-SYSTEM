using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers.Admin;

[Route("api/admin/insurance-types")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminInsuranceTypesController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public AdminInsuranceTypesController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<InsuranceTypeDto>>> List()
    {
        var types = await _db.InsuranceTypes.OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
        var counts = await _db.InsurancePlans.GroupBy(p => p.InsuranceTypeId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        return Ok(types.Select(t => t.ToDto(counts.GetValueOrDefault(t.Id))));
    }

    [HttpPost]
    public async Task<ActionResult<InsuranceTypeDto>> Create(InsuranceTypeRequest req)
    {
        if (await _db.InsuranceTypes.AnyAsync(t => t.Code == req.Code)) return ValidationField(nameof(req.Code), "This code is already used.");
        var t = new InsuranceType();
        Apply(t, req);
        _db.InsuranceTypes.Add(t);
        await _db.SaveChangesAsync();
        _audit.Log("InsuranceType.Created", nameof(InsuranceType), t.Id.ToString(), t.Code);
        await _db.SaveChangesAsync();
        return Ok(t.ToDto());
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<InsuranceTypeDto>> Update(int id, InsuranceTypeRequest req)
    {
        var t = await _db.InsuranceTypes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Insurance type not found.", 404);
        if (req.Code != t.Code && await _db.InsuranceTypes.AnyAsync(x => x.Code == req.Code)) return ValidationField(nameof(req.Code), "This code is already used.");
        Apply(t, req);
        t.UpdatedAt = DateTime.UtcNow;
        _audit.Log("InsuranceType.Updated", nameof(InsuranceType), id.ToString(), t.Code);
        await _db.SaveChangesAsync();
        return Ok(t.ToDto(await _db.InsurancePlans.CountAsync(p => p.InsuranceTypeId == id)));
    }

    [HttpPost("{id:int}/toggle-active")]
    public async Task<ActionResult<MessageResponse>> Toggle(int id)
    {
        var t = await _db.InsuranceTypes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Insurance type not found.", 404);
        t.IsActive = !t.IsActive;
        t.UpdatedAt = DateTime.UtcNow;
        _audit.Log(t.IsActive ? "InsuranceType.Activated" : "InsuranceType.Deactivated", nameof(InsuranceType), id.ToString(), t.Code);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(t.IsActive ? "Category activated." : "Category deactivated. Its plans are hidden from customers."));
    }

    /// <summary>Only categories without plans can be deleted; otherwise deactivate them.</summary>
    [HttpDelete("{id:int}")]
    public async Task<ActionResult<MessageResponse>> Delete(int id)
    {
        var t = await _db.InsuranceTypes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Insurance type not found.", 404);
        if (await _db.InsurancePlans.AnyAsync(p => p.InsuranceTypeId == id))
            throw new AppException("This category has plans. Deactivate it instead, or delete its plans first.");
        _db.InsuranceTypes.Remove(t);
        _audit.Log("InsuranceType.Deleted", nameof(InsuranceType), id.ToString(), t.Code);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Category deleted."));
    }

    private static void Apply(InsuranceType t, InsuranceTypeRequest r)
    {
        t.Code = r.Code.Trim().ToUpperInvariant();
        t.Name = r.Name.Trim();
        t.NameBn = string.IsNullOrWhiteSpace(r.NameBn) ? null : r.NameBn.Trim();
        t.Description = r.Description.Trim();
        t.DescriptionBn = string.IsNullOrWhiteSpace(r.DescriptionBn) ? null : r.DescriptionBn.Trim();
        t.Icon = string.IsNullOrWhiteSpace(r.Icon) ? "Shield" : r.Icon.Trim();
        t.InsuredItemLabel = string.IsNullOrWhiteSpace(r.InsuredItemLabel) ? null : r.InsuredItemLabel.Trim();
        t.ClaimCategories = string.Join(",", r.ClaimCategories.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        t.IsActive = r.IsActive;
        t.SortOrder = r.SortOrder;
    }
}

[Route("api/admin/plans")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminPlansController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public AdminPlansController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<InsurancePlanDto>>> List([FromQuery] int? typeId, [FromQuery] string? search)
    {
        var q = _db.InsurancePlans.Include(p => p.InsuranceType).AsQueryable();
        if (typeId is > 0) q = q.Where(p => p.InsuranceTypeId == typeId);
        if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); q = q.Where(p => p.Name.Contains(s) || p.Code.Contains(s)); }
        var plans = await q.OrderBy(p => p.InsuranceType!.SortOrder).ThenBy(p => p.Name).ToListAsync();
        var counts = await _db.Policies.GroupBy(p => p.InsurancePlanId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        return Ok(plans.Select(p => p.ToDto(counts.GetValueOrDefault(p.Id))));
    }

    [HttpPost]
    public async Task<ActionResult<InsurancePlanDto>> Create(InsurancePlanRequest req)
    {
        if (!await _db.InsuranceTypes.AnyAsync(t => t.Id == req.InsuranceTypeId)) return ValidationField(nameof(req.InsuranceTypeId), "Choose an insurance type.");
        if (await _db.InsurancePlans.AnyAsync(p => p.Code == req.Code)) return ValidationField(nameof(req.Code), "This code is already used.");
        var plan = new InsurancePlan();
        Apply(plan, req);
        _db.InsurancePlans.Add(plan);
        await _db.SaveChangesAsync();
        _audit.Log("Plan.Created", nameof(InsurancePlan), plan.Id.ToString(), plan.Code);
        await _db.SaveChangesAsync();
        await _db.Entry(plan).Reference(p => p.InsuranceType).LoadAsync();
        return Ok(plan.ToDto());
    }

    /// <summary>Changes apply to new applications; existing policies keep the premium they were issued with.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<InsurancePlanDto>> Update(int id, InsurancePlanRequest req)
    {
        var plan = await _db.InsurancePlans.Include(p => p.InsuranceType).FirstOrDefaultAsync(p => p.Id == id) ?? throw new AppException("Plan not found.", 404);
        if (req.Code != plan.Code && await _db.InsurancePlans.AnyAsync(p => p.Code == req.Code)) return ValidationField(nameof(req.Code), "This code is already used.");
        if (!await _db.InsuranceTypes.AnyAsync(t => t.Id == req.InsuranceTypeId)) return ValidationField(nameof(req.InsuranceTypeId), "Choose an insurance type.");
        var before = $"rate {plan.BaseRatePercent}% cover {plan.MinCoverage:N0}-{plan.MaxCoverage:N0}";
        Apply(plan, req);
        plan.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Plan.Updated", nameof(InsurancePlan), id.ToString(), $"{plan.Code}: {before} -> rate {plan.BaseRatePercent}% cover {plan.MinCoverage:N0}-{plan.MaxCoverage:N0}");
        await _db.SaveChangesAsync();
        await _db.Entry(plan).Reference(p => p.InsuranceType).LoadAsync();
        return Ok(plan.ToDto(await _db.Policies.CountAsync(p => p.InsurancePlanId == id)));
    }

    [HttpPost("{id:int}/toggle-active")]
    public async Task<ActionResult<MessageResponse>> Toggle(int id)
    {
        var plan = await _db.InsurancePlans.FirstOrDefaultAsync(p => p.Id == id) ?? throw new AppException("Plan not found.", 404);
        plan.IsActive = !plan.IsActive;
        plan.UpdatedAt = DateTime.UtcNow;
        _audit.Log(plan.IsActive ? "Plan.Activated" : "Plan.Deactivated", nameof(InsurancePlan), id.ToString(), plan.Code);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(plan.IsActive ? "Plan activated." : "Plan deactivated. Existing policies are not affected."));
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<MessageResponse>> Delete(int id)
    {
        var plan = await _db.InsurancePlans.FirstOrDefaultAsync(p => p.Id == id) ?? throw new AppException("Plan not found.", 404);
        if (await _db.Policies.AnyAsync(p => p.InsurancePlanId == id)) throw new AppException("This plan has policies. Deactivate it instead.");
        _db.InsurancePlans.Remove(plan);
        _audit.Log("Plan.Deleted", nameof(InsurancePlan), id.ToString(), plan.Code);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Plan deleted."));
    }

    private static void Apply(InsurancePlan p, InsurancePlanRequest r)
    {
        p.InsuranceTypeId = r.InsuranceTypeId;
        p.Code = r.Code.Trim().ToUpperInvariant();
        p.Name = r.Name.Trim();
        p.NameBn = string.IsNullOrWhiteSpace(r.NameBn) ? null : r.NameBn.Trim();
        p.Description = r.Description.Trim();
        p.CoverageDetails = r.CoverageDetails.Trim();
        p.Exclusions = r.Exclusions.Trim();
        p.Terms = r.Terms.Trim();
        p.Eligibility = r.Eligibility.Trim();
        p.MinCoverage = r.MinCoverage;
        p.MaxCoverage = r.MaxCoverage;
        p.BaseRatePercent = r.BaseRatePercent;
        p.MinAnnualPremium = r.MinAnnualPremium;
        p.DurationMonths = r.DurationMonths;
        p.MinAge = r.MinAge;
        p.MaxAge = r.MaxAge;
        p.AgeRated = r.AgeRated;
        p.WaitingPeriodDays = r.WaitingPeriodDays;
        p.GracePeriodDays = r.GracePeriodDays;
        p.LateFeePercent = r.LateFeePercent;
        p.Deductible = r.Deductible;
        p.ClaimCoveragePercent = r.ClaimCoveragePercent;
        p.AllowedFrequencies = string.Join(",", r.AllowedFrequencies.Distinct());
        p.RequiresNominee = r.RequiresNominee;
        p.IsActive = r.IsActive;
    }
}

[Route("api/admin/policies")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminPoliciesController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly PolicyService _policies;
    private readonly DetailBuilder _details;
    private readonly FileStorageService _files;
    private readonly PdfService _pdf;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminPoliciesController(AppDbContext db, PolicyService policies, DetailBuilder details, FileStorageService files, PdfService pdf,
        AuditService audit, NotificationService notify)
    {
        _db = db; _policies = policies; _details = details; _files = files; _pdf = pdf; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<PolicySummaryDto>>> List([FromQuery] PageQuery q, [FromQuery] string? type,
        [FromQuery] int? customerId, [FromQuery] int? agentId)
        => Ok(await AdminStats.PolicyPageAsync(_db, q, agentId, type, customerId));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PolicyDetailDto>> Get(int id) => Ok(await _details.PolicyAsync(id));

    [HttpPost("{id:int}/approve")]
    public async Task<ActionResult<MessageResponse>> Approve(int id, ApprovePolicyRequest req)
    {
        var policy = await _policies.LoadAsync(id);
        await _policies.ApproveAsync(policy, req.StartDate, req.Note, CurrentUserId);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse($"{policy.PolicyNumber} approved. The customer can now pay the first premium."));
    }

    [HttpPost("{id:int}/reject")]
    public async Task<ActionResult<MessageResponse>> Reject(int id, ReasonRequest req)
    {
        var policy = await _policies.LoadAsync(id);
        _policies.Reject(policy, req.Reason, CurrentUserId);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse($"{policy.PolicyNumber} rejected."));
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<MessageResponse>> Cancel(int id, ReasonRequest req)
    {
        var policy = await _policies.LoadAsync(id);
        await _policies.CancelAsync(policy, req.Reason, byCustomer: false);
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse($"{policy.PolicyNumber} cancelled."));
    }

    [HttpPost("{id:int}/assign-agent")]
    public async Task<ActionResult<MessageResponse>> AssignAgent(int id, AssignAgentRequest req)
    {
        var policy = await _db.Policies.FirstOrDefaultAsync(p => p.Id == id) ?? throw new AppException("Policy not found.", 404);
        Agent? agent = null;
        if (req.AgentId.HasValue)
            agent = await _db.Agents.FirstOrDefaultAsync(a => a.Id == req.AgentId && a.Status == AccountStatus.Active)
                ?? throw new AppException("Active agent not found.", 404);
        policy.AgentId = agent?.Id;
        policy.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Policy.AgentAssigned", nameof(Policy), id.ToString(), agent?.AgentCode ?? "none");
        if (agent != null)
            _notify.Notify(agent.UserId, "Policy assigned", $"{policy.PolicyNumber} is now assigned to you.", null, null, "info", $"/agent/policies/{id}");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(agent == null ? "Agent removed from the policy." : $"Policy assigned to {agent.FullName}."));
    }

    [HttpGet("{id:int}/documents/{docId:int}")]
    public async Task<IActionResult> Document(int id, int docId)
    {
        var doc = await _db.PolicyDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.PolicyId == id) ?? throw new AppException("Document not found.", 404);
        return StoredFile(_files, doc.FilePath, doc.ContentType, doc.FileName);
    }

    [HttpGet("{id:int}/certificate")]
    public async Task<IActionResult> Certificate(int id)
    {
        var d = await _details.PolicyAsync(id);
        return File(_pdf.PolicyCertificate(d), "application/pdf", $"{d.Policy.PolicyNumber}.pdf");
    }
}

[Route("api/admin/premiums")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminPremiumsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly PolicyService _policies;
    private readonly PdfService _pdf;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminPremiumsController(AppDbContext db, PolicyService policies, PdfService pdf, AuditService audit, NotificationService notify)
    {
        _db = db; _policies = policies; _pdf = pdf; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<PremiumDto>>> List([FromQuery] PageQuery q, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await AdminStats.PremiumPageAsync(_db, q, from, to, null));

    /// <summary>Records a payment received at the office or by bank transfer.</summary>
    [HttpPost("{id:int}/record-payment")]
    public async Task<ActionResult<MessageResponse>> Record(int id, RecordPaymentRequest req)
    {
        var p = await _policies.RecordPaymentAsync(id, req.Method!.Value, req.TransactionId, CurrentUserId, req.Note ?? "Recorded by admin");
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse($"Payment recorded. Receipt {p.ReceiptNumber}."));
    }

    [HttpPost("{id:int}/waive-late-fee")]
    public async Task<ActionResult<MessageResponse>> WaiveLateFee(int id, ReasonRequest req)
    {
        var p = await _db.PremiumPayments.Include(x => x.Policy).ThenInclude(x => x!.InsurancePlan).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new AppException("Premium not found.", 404);
        if (p.Status is not (PremiumStatus.Pending or PremiumStatus.Overdue)) throw new AppException("Only unpaid premiums can be changed.");
        // Moving the due date to today removes the late fee; the reason is kept in the audit log.
        var oldDue = p.DueDate;
        p.DueDate = DateTime.UtcNow.Date;
        p.LateFee = 0;
        p.Status = PremiumStatus.Pending;
        p.Note = $"Late fee waived: {req.Reason}";
        p.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Premium.LateFeeWaived", nameof(PremiumPayment), id.ToString(), $"due {oldDue:yyyy-MM-dd} -> today: {req.Reason}");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Late fee waived. The instalment is due today."));
    }

    [HttpGet("{id:int}/invoice")]
    public async Task<IActionResult> Invoice(int id)
    {
        var p = await _db.PremiumPayments.WithSummary().FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Premium not found.", 404);
        return File(_pdf.Invoice(p.ToDto(), p.Policy!.Customer!.FullName, p.Policy.Customer.CustomerCode), "application/pdf", $"{p.InvoiceNumber}.pdf");
    }

    [HttpGet("{id:int}/receipt")]
    public async Task<IActionResult> Receipt(int id)
    {
        var p = await _db.PremiumPayments.WithSummary().FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Premium not found.", 404);
        if (p.Status != PremiumStatus.Paid) throw new AppException("A receipt is available after payment.");
        return File(_pdf.Receipt(p.ToDto(), p.Policy!.Customer!.FullName, p.Policy.Customer.CustomerCode), "application/pdf", $"{p.ReceiptNumber}.pdf");
    }

    /// <summary>Runs the daily job now: overdue premiums, lapses, expiries and reminders.</summary>
    [HttpPost("run-maintenance")]
    public async Task<ActionResult<MessageResponse>> RunMaintenance()
    {
        var result = await _policies.RefreshAsync();
        _audit.Log("System.MaintenanceRun", "System", null, result);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse($"Done: {result}."));
    }
}

[Route("api/admin/commissions")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCommissionsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminCommissionsController(AppDbContext db, AuditService audit, NotificationService notify) { _db = db; _audit = audit; _notify = notify; }

    [HttpGet]
    public async Task<ActionResult<PagedResult<CommissionDto>>> List([FromQuery] PageQuery q, [FromQuery] int? agentId)
        => Ok(await AdminStats.CommissionPageAsync(_db, q, agentId));

    /// <summary>Marks all pending commissions of an agent as paid with one payout reference.</summary>
    [HttpPost("pay-agent/{agentId:int}")]
    public async Task<ActionResult<MessageResponse>> PayAgent(int agentId, ReferenceRequest req)
    {
        var agent = await _db.Agents.FirstOrDefaultAsync(a => a.Id == agentId) ?? throw new AppException("Agent not found.", 404);
        var pending = await _db.Commissions.Where(c => c.AgentId == agentId && c.Status == CommissionStatus.Pending).ToListAsync();
        if (pending.Count == 0) throw new AppException("This agent has no pending commission.");
        var now = DateTime.UtcNow;
        foreach (var c in pending) { c.Status = CommissionStatus.Paid; c.PaidAt = now; c.PayoutReference = req.Reference.Trim(); }
        var total = pending.Sum(c => c.Amount);
        _audit.Log("Commission.Paid", nameof(Commission), agentId.ToString(), $"{agent.AgentCode}: {pending.Count} items, BDT {total:N2}, ref {req.Reference}");
        _notify.Notify(agent.UserId, "Commission paid", $"BDT {total:N2} commission was paid (reference {req.Reference}).", null, null, "success", "/agent/commissions", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse($"Paid BDT {total:N2} to {agent.FullName}."));
    }
}

[Route("api/admin/claims")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminClaimsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly ClaimService _claims;
    private readonly DetailBuilder _details;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminClaimsController(AppDbContext db, ClaimService claims, DetailBuilder details, FileStorageService files, AuditService audit,
        NotificationService notify)
    {
        _db = db; _claims = claims; _details = details; _files = files; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<ClaimSummaryDto>>> List([FromQuery] PageQuery q, [FromQuery] int? officerId)
        => Ok(await AdminStats.ClaimPageAsync(_db, q, officerId, false));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClaimDetailDto>> Get(int id) => Ok(await _details.ClaimAsync(id, viewerIsAdmin: true));

    [HttpPost("{id:int}/assign")]
    public async Task<ActionResult<MessageResponse>> Assign(int id, AssignClaimRequest req)
    {
        var c = await _db.Claims.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Claim not found.", 404);
        if (c.Status is not (ClaimStatus.Submitted or ClaimStatus.UnderReview)) throw new AppException("Only claims under review can be reassigned.");
        var officer = await _db.ClaimOfficers.FirstOrDefaultAsync(o => o.Id == req.OfficerId && o.Status == AccountStatus.Active)
            ?? throw new AppException("Active claim officer not found.", 404);
        c.AssignedOfficerId = officer.Id;
        if (c.Status == ClaimStatus.Submitted) { c.Status = ClaimStatus.UnderReview; c.ReviewStartedAt = DateTime.UtcNow; }
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Claim.Assigned", "Claim", id.ToString(), $"{c.ClaimNumber} -> {officer.OfficerCode}");
        _notify.Notify(officer.UserId, "Claim assigned to you", $"{c.ClaimNumber} ({c.Customer!.FullName}, BDT {c.ClaimAmount:N2}).", null, null, "info", $"/officer/claims/{id}");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse($"Assigned to {officer.FullName}."));
    }

    [HttpPost("{id:int}/decide")]
    public async Task<ActionResult<MessageResponse>> Decide(int id, ClaimDecisionRequest req)
    {
        var c = await _db.Claims.Include(x => x.Customer).Include(x => x.Policy).ThenInclude(p => p!.InsurancePlan)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Claim not found.", 404);
        await _claims.DecideAsync(c, req.Approve, req.Amount, req.Reason, CurrentUserId, CurrentRole);
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse(req.Approve ? $"Claim approved for BDT {c.ApprovedAmount:N2}. The payout is now pending." : "Claim rejected."));
    }

    [HttpGet("{id:int}/documents/{docId:int}")]
    public async Task<IActionResult> Document(int id, int docId)
    {
        var doc = await _db.ClaimDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.ClaimId == id) ?? throw new AppException("Document not found.", 404);
        return StoredFile(_files, doc.FilePath, doc.ContentType, doc.FileName);
    }
}

[Route("api/admin/claim-payments")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminClaimPaymentsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminClaimPaymentsController(AppDbContext db, AuditService audit, NotificationService notify) { _db = db; _audit = audit; _notify = notify; }

    [HttpGet]
    public async Task<ActionResult<PagedResult<ClaimPaymentDto>>> List([FromQuery] PageQuery q)
    {
        var query = _db.ClaimPayments.Include(p => p.Claim).ThenInclude(c => c!.Customer).Include(p => p.BankAccount).AsQueryable();
        if (Enum.TryParse<ClaimPaymentStatus>(q.Status, true, out var st)) query = query.Where(p => p.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(p => (p.Claim!.ClaimNumber != null && p.Claim.ClaimNumber.Contains(s)) || p.Claim!.Customer!.FullName.Contains(s)
                || (p.Reference != null && p.Reference.Contains(s)));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(p => p.CreatedAt).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<ClaimPaymentDto>(items.Select(p => p.ToDto()).ToList(), total, q.Page, q.PageSize));
    }

    [HttpPost("{id:int}/mark-paid")]
    public async Task<ActionResult<MessageResponse>> MarkPaid(int id, ReferenceRequest req)
    {
        var p = await _db.ClaimPayments.Include(x => x.Claim).ThenInclude(c => c!.Customer).Include(x => x.BankAccount)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Payout not found.", 404);
        if (p.Status == ClaimPaymentStatus.Paid) throw new AppException("This payout is already paid.");
        if (p.BankAccount is not { Status: VerificationStatus.Verified, IsDeleted: false })
            throw new AppException("The bank account is no longer verified. Ask the customer to update it first.");
        var now = DateTime.UtcNow;
        p.Status = ClaimPaymentStatus.Paid;
        p.Reference = req.Reference.Trim();
        p.FailureReason = null;
        p.PaidAt = now;
        p.ProcessedById = CurrentUserId;
        var claim = p.Claim!;
        claim.Status = ClaimStatus.Paid;
        claim.PaidAt = now;
        claim.UpdatedAt = now;
        _audit.Log("ClaimPayment.Paid", nameof(ClaimPayment), id.ToString(), $"{claim.ClaimNumber} BDT {p.Amount:N2} ref {p.Reference}");
        _notify.Notify(claim.Customer!.UserId, "Claim payment sent",
            $"BDT {p.Amount:N2} for claim {claim.ClaimNumber} was sent to your {p.BankAccount.BankName} account ending {Mask.Tail(p.BankAccount.AccountNumber, 4)}. Reference {p.Reference}.",
            "দাবির টাকা পাঠানো হয়েছে", $"দাবি {claim.ClaimNumber}-এর BDT {p.Amount:N2} আপনার ব্যাংক অ্যাকাউন্টে পাঠানো হয়েছে। রেফারেন্স {p.Reference}।",
            "success", $"/app/claims/{claim.Id}", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Payout marked as paid."));
    }

    [HttpPost("{id:int}/fail")]
    public async Task<ActionResult<MessageResponse>> Fail(int id, ReasonRequest req)
    {
        var p = await _db.ClaimPayments.Include(x => x.Claim).ThenInclude(c => c!.Customer).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new AppException("Payout not found.", 404);
        if (p.Status == ClaimPaymentStatus.Paid) throw new AppException("This payout is already paid.");
        p.Status = ClaimPaymentStatus.Failed;
        p.FailureReason = req.Reason;
        p.ProcessedById = CurrentUserId;
        _audit.Log("ClaimPayment.Failed", nameof(ClaimPayment), id.ToString(), req.Reason);
        _notify.Notify(p.Claim!.Customer!.UserId, "Claim payment problem",
            $"We could not send the money for claim {p.Claim.ClaimNumber}: {req.Reason}. Please check your bank account details.",
            "দাবির টাকা পাঠাতে সমস্যা", $"দাবি {p.Claim.ClaimNumber}-এর টাকা পাঠানো যায়নি: {req.Reason}। ব্যাংক অ্যাকাউন্ট যাচাই করুন।",
            "danger", "/app/bank-accounts", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Payout marked as failed."));
    }

    /// <summary>Retries a failed payout, optionally to the customer's current primary verified account.</summary>
    [HttpPost("{id:int}/retry")]
    public async Task<ActionResult<MessageResponse>> Retry(int id)
    {
        var p = await _db.ClaimPayments.Include(x => x.Claim).FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Payout not found.", 404);
        if (p.Status != ClaimPaymentStatus.Failed) throw new AppException("Only failed payouts can be retried.");
        var bank = await _db.BankAccounts.Where(b => b.CustomerId == p.Claim!.CustomerId && !b.IsDeleted && b.Status == VerificationStatus.Verified)
            .OrderByDescending(b => b.IsPrimary).FirstOrDefaultAsync() ?? throw new AppException("The customer has no verified bank account.");
        p.BankAccountId = bank.Id;
        p.Claim!.BankAccountId = bank.Id;
        p.Status = ClaimPaymentStatus.Pending;
        p.FailureReason = null;
        _audit.Log("ClaimPayment.Retried", nameof(ClaimPayment), id.ToString(), $"to account {Mask.Tail(bank.AccountNumber)}");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Payout is pending again."));
    }
}

[Route("api/admin/bank-accounts")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminBankAccountsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminBankAccountsController(AppDbContext db, AuditService audit, NotificationService notify) { _db = db; _audit = audit; _notify = notify; }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminBankAccountItem>>> List([FromQuery] PageQuery q)
    {
        var query = _db.BankAccounts.Where(b => !b.IsDeleted);
        if (Enum.TryParse<VerificationStatus>(q.Status, true, out var st)) query = query.Where(b => b.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(b => b.Customer!.FullName.Contains(s) || b.BankName.Contains(s) || b.AccountHolderName.Contains(s)
                || (b.Customer.CustomerCode != null && b.Customer.CustomerCode.Contains(s)));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(b => b.UpdatedAt).Skip(skip).Take(take)
            .Select(b => new AdminBankAccountItem(b.Id, b.CustomerId, b.Customer!.FullName, b.Customer.CustomerCode, b.BankName, b.BranchName,
                b.AccountHolderName, b.AccountNumber, b.RoutingNumber, b.IsPrimary, b.Status, b.RejectionReason, b.CreatedAt, b.UpdatedAt))
            .ToListAsync();
        items = items.Select(i => i with { AccountNumber = Mask.Tail(i.AccountNumber) }).ToList();
        return Ok(new PagedResult<AdminBankAccountItem>(items, total, q.Page, q.PageSize));
    }

    /// <summary>Shows the full account number to the verifier (logged).</summary>
    [HttpGet("{id:int}/reveal")]
    public async Task<ActionResult<object>> Reveal(int id)
    {
        var b = await _db.BankAccounts.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Bank account not found.", 404);
        _audit.Log("BankAccount.Revealed", nameof(BankAccount), id.ToString());
        await _db.SaveChangesAsync();
        return Ok(new { accountNumber = b.AccountNumber });
    }

    [HttpGet("{id:int}/history")]
    public async Task<ActionResult<IEnumerable<BankVerificationDto>>> History(int id)
        => Ok((await _db.BankVerifications.Where(v => v.BankAccountId == id).OrderByDescending(v => v.CreatedAt).ToListAsync()).Select(v => v.ToDto()));

    [HttpPost("{id:int}/verify")]
    public async Task<ActionResult<MessageResponse>> Verify(int id) => await Decide(id, true, null);

    [HttpPost("{id:int}/reject")]
    public async Task<ActionResult<MessageResponse>> Reject(int id, ReasonRequest req) => await Decide(id, false, req.Reason);

    private async Task<ActionResult<MessageResponse>> Decide(int id, bool verify, string? reason)
    {
        var b = await _db.BankAccounts.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted)
            ?? throw new AppException("Bank account not found.", 404);
        var admin = await _db.Users.Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync();
        b.Status = verify ? VerificationStatus.Verified : VerificationStatus.Rejected;
        b.RejectionReason = verify ? null : reason;
        b.VerifiedAt = verify ? DateTime.UtcNow : null;
        b.VerifiedById = CurrentUserId;
        b.UpdatedAt = DateTime.UtcNow;
        _db.BankVerifications.Add(new BankVerification
        {
            BankAccountId = id, Action = verify ? "Verified" : "Rejected", StatusAfter = b.Status, Note = reason, ActorId = CurrentUserId, ActorName = admin
        });
        _audit.Log(verify ? "BankAccount.Verified" : "BankAccount.Rejected", nameof(BankAccount), id.ToString(), reason);
        _notify.Notify(b.Customer!.UserId, verify ? "Bank account verified" : "Bank account rejected",
            verify ? $"Your {b.BankName} account ending {Mask.Tail(b.AccountNumber, 4)} is verified for claim payouts."
                   : $"Your {b.BankName} account was rejected: {reason}",
            verify ? "ব্যাংক অ্যাকাউন্ট যাচাই সম্পন্ন" : "ব্যাংক অ্যাকাউন্ট প্রত্যাখ্যাত",
            verify ? $"আপনার {b.BankName} অ্যাকাউন্ট দাবির টাকা পাওয়ার জন্য যাচাই হয়েছে।" : $"আপনার {b.BankName} অ্যাকাউন্ট প্রত্যাখ্যাত: {reason}",
            verify ? "success" : "danger", "/app/bank-accounts", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse(verify ? "Bank account verified." : "Bank account rejected."));
    }
}

[Route("api/admin/nominees")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminNomineesController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminNomineesController(AppDbContext db, FileStorageService files, AuditService audit, NotificationService notify)
    {
        _db = db; _files = files; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminNomineeItem>>> List([FromQuery] PageQuery q, [FromQuery] bool includeDeleted = false)
    {
        var query = _db.Nominees.AsQueryable();
        if (!includeDeleted) query = query.Where(n => !n.IsDeleted);
        if (Enum.TryParse<VerificationStatus>(q.Status, true, out var st)) query = query.Where(n => n.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(n => n.FullName.Contains(s) || n.Customer!.FullName.Contains(s) || n.Relationship.Contains(s)
                || (n.Customer.CustomerCode != null && n.Customer.CustomerCode.Contains(s)));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(n => n.UpdatedAt).Skip(skip).Take(take)
            .Select(n => new AdminNomineeItem(n.Id, n.CustomerId, n.Customer!.FullName, n.Customer.CustomerCode, n.FullName, n.Relationship,
                n.NidNumber, n.Phone, n.DateOfBirth, n.SharePercentage, n.DocumentPath != null, n.Status, n.ReviewNote, n.IsDeleted, n.CreatedAt, n.UpdatedAt))
            .ToListAsync();
        items = items.Select(i => i with { NidNumber = i.NidNumber == null ? null : Mask.Tail(i.NidNumber, 3) }).ToList();
        return Ok(new PagedResult<AdminNomineeItem>(items, total, q.Page, q.PageSize));
    }

    [HttpGet("{id:int}/document")]
    public async Task<IActionResult> Document(int id)
    {
        var n = await _db.Nominees.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Nominee not found.", 404);
        return StoredFile(_files, n.DocumentPath, n.DocumentContentType ?? "application/octet-stream", n.DocumentName);
    }

    [HttpPost("{id:int}/verify")]
    public async Task<ActionResult<MessageResponse>> Verify(int id) => await Decide(id, true, null);

    [HttpPost("{id:int}/reject")]
    public async Task<ActionResult<MessageResponse>> Reject(int id, ReasonRequest req) => await Decide(id, false, req.Reason);

    private async Task<ActionResult<MessageResponse>> Decide(int id, bool verify, string? reason)
    {
        var n = await _db.Nominees.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted)
            ?? throw new AppException("Nominee not found.", 404);
        n.Status = verify ? VerificationStatus.Verified : VerificationStatus.Rejected;
        n.ReviewNote = reason;
        n.ReviewedAt = DateTime.UtcNow;
        n.ReviewedById = CurrentUserId;
        n.UpdatedAt = DateTime.UtcNow;
        _audit.Log(verify ? "Nominee.Verified" : "Nominee.Rejected", nameof(Nominee), id.ToString(), reason);
        _notify.Notify(n.Customer!.UserId, verify ? "Nominee verified" : "Nominee details rejected",
            verify ? $"{n.FullName} is verified as your nominee." : $"{n.FullName}: {reason}. Please update the details.",
            verify ? "নমিনি যাচাই সম্পন্ন" : "নমিনির তথ্য প্রত্যাখ্যাত",
            verify ? $"{n.FullName} আপনার নমিনি হিসেবে যাচাই হয়েছেন।" : $"{n.FullName}: {reason}। তথ্য হালনাগাদ করুন।",
            verify ? "success" : "warning", "/app/nominees");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(verify ? "Nominee verified." : "Nominee rejected."));
    }
}

[Route("api/admin/complaints")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminComplaintsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminComplaintsController(AppDbContext db, AuditService audit, NotificationService notify) { _db = db; _audit = audit; _notify = notify; }

    [HttpGet]
    public async Task<ActionResult<PagedResult<ComplaintDto>>> List([FromQuery] PageQuery q)
    {
        var query = _db.Complaints.Include(c => c.Customer).AsQueryable();
        if (Enum.TryParse<ComplaintStatus>(q.Status, true, out var st)) query = query.Where(c => c.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(c => c.Subject.Contains(s) || c.Customer!.FullName.Contains(s) || c.Category.Contains(s)
                || (c.ComplaintNumber != null && c.ComplaintNumber.Contains(s)));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(c => c.CreatedAt).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<ComplaintDto>(items.Select(c => c.ToDto()).ToList(), total, q.Page, q.PageSize));
    }

    [HttpPost("{id:int}/respond")]
    public async Task<ActionResult<ComplaintDto>> Respond(int id, RespondComplaintRequest req)
    {
        var c = await _db.Complaints.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Complaint not found.", 404);
        c.AdminResponse = req.Response.Trim();
        c.Status = req.Status!.Value;
        c.RespondedById = CurrentUserId;
        c.RespondedAt = DateTime.UtcNow;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Complaint.Responded", nameof(Complaint), id.ToString(), $"{c.ComplaintNumber} status {c.Status}");
        _notify.Notify(c.Customer!.UserId, "Complaint updated", $"{c.ComplaintNumber} \"{c.Subject}\" – {c.Status}: {c.AdminResponse}",
            "অভিযোগ হালনাগাদ", $"{c.ComplaintNumber} \"{c.Subject}\" – উত্তর: {c.AdminResponse}", "info", "/app/support", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(c.ToDto());
    }
}

[Route("api/admin/reports")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminReportsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly ReportService _reports;
    private readonly PdfService _pdf;
    private readonly AuditService _audit;

    public AdminReportsController(AppDbContext db, ReportService reports, PdfService pdf, AuditService audit)
    {
        _db = db; _reports = reports; _pdf = pdf; _audit = audit;
    }

    [HttpGet("types")]
    public ActionResult<IEnumerable<object>> Types() => Ok(ReportService.Types.Select(t => new { type = t.Type, title = t.Title }));

    [HttpGet("{type}")]
    public async Task<ActionResult<ReportResult>> Get(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? agentId)
        => Ok(await _reports.BuildAsync(type, from, to, agentId));

    [HttpGet("{type}/pdf")]
    public async Task<IActionResult> Pdf(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? agentId)
    {
        var r = await _reports.BuildAsync(type, from, to, agentId);
        _audit.Log("Report.ExportedPdf", "Report", type, $"{r.From:yyyy-MM-dd} to {r.To:yyyy-MM-dd}");
        await _db.SaveChangesAsync();
        return File(_pdf.Report(r), "application/pdf", $"{r.Type}-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.pdf");
    }

    [HttpGet("{type}/csv")]
    public async Task<IActionResult> Csv(string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? agentId)
    {
        var r = await _reports.BuildAsync(type, from, to, agentId);
        _audit.Log("Report.ExportedCsv", "Report", type, $"{r.From:yyyy-MM-dd} to {r.To:yyyy-MM-dd}");
        await _db.SaveChangesAsync();
        return File(ReportExport.Csv(r), "text/csv", $"{r.Type}-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.csv");
    }
}
