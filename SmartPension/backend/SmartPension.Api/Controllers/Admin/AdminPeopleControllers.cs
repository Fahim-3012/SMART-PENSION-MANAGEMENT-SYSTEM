using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers.Admin;

[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminDashboardController : ApiControllerBase
{
    private readonly AppDbContext _db;
    public AdminDashboardController(AppDbContext db) => _db = db;

    [HttpGet("dashboard")]
    public async Task<ActionResult<AdminDashboardDto>> Dashboard()
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var chartStart = monthStart.AddMonths(-11);

        var policyStatus = (await _db.Policies.GroupBy(p => p.Status)
                .Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(p => p.CoverageAmount) }).ToListAsync())
            .Select(x => new NameCount(x.Key.ToString(), x.Count, x.Sum)).OrderByDescending(x => x.Count).ToList();
        var claimStatus = (await _db.Claims.GroupBy(c => c.Status)
                .Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(c => c.ClaimAmount) }).ToListAsync())
            .Select(x => new NameCount(x.Key.ToString(), x.Count, x.Sum)).OrderByDescending(x => x.Count).ToList();
        var byType = await _db.Policies.Where(p => p.Status == PolicyStatus.Active)
            .GroupBy(p => p.InsurancePlan!.InsuranceType!.Name)
            .Select(g => new NameCount(g.Key, g.Count(), g.Sum(p => p.CoverageAmount))).ToListAsync();

        var paid = await _db.PremiumPayments.Where(p => p.Status == PremiumStatus.Paid && p.PaidAt >= chartStart)
            .Select(p => new { At = p.PaidAt!.Value, p.AmountPaid }).ToListAsync();
        var payouts = await _db.ClaimPayments.Where(p => p.Status == ClaimPaymentStatus.Paid && p.PaidAt >= chartStart)
            .Select(p => new { At = p.PaidAt!.Value, p.Amount }).ToListAsync();
        var chart = Enumerable.Range(0, 12).Select(i =>
        {
            var m = chartStart.AddMonths(i);
            return new ChartPoint(m.ToString("MMM yy", CultureInfo.InvariantCulture), m.Year, m.Month,
                paid.Where(x => x.At.Year == m.Year && x.At.Month == m.Month).Sum(x => x.AmountPaid),
                payouts.Where(x => x.At.Year == m.Year && x.At.Month == m.Month).Sum(x => x.Amount));
        }).ToList();

        var openPremiums = _db.PremiumPayments.Where(p => (p.Status == PremiumStatus.Pending || p.Status == PremiumStatus.Overdue)
            && (p.Policy!.Status == PolicyStatus.Active || p.Policy.Status == PolicyStatus.Approved || p.Policy.Status == PolicyStatus.Lapsed));
        var recentApps = await _db.Policies.WithSummary().Where(p => p.Status == PolicyStatus.Pending).OrderBy(p => p.AppliedAt).Take(5).ToListAsync();
        var recentClaims = await _db.Claims.WithSummary()
            .Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.UnderReview || c.Status == ClaimStatus.Recommended)
            .OrderBy(c => c.SubmittedAt).Take(5).ToListAsync();
        int PolicyCount(string status) => policyStatus.FirstOrDefault(x => x.Name == status)?.Count ?? 0;
        int ClaimCount(params string[] statuses) => claimStatus.Where(x => statuses.Contains(x.Name)).Sum(x => x.Count);

        return Ok(new AdminDashboardDto(
            await _db.Customers.CountAsync(), await _db.Customers.CountAsync(c => c.CreatedAt >= monthStart),
            PolicyCount("Active"), PolicyCount("Pending"), PolicyCount("Approved") + PolicyCount("Active") + PolicyCount("Expired") + PolicyCount("Lapsed"), PolicyCount("Rejected"),
            await _db.PremiumPayments.Where(p => p.Status == PremiumStatus.Paid).SumAsync(p => (decimal?)p.AmountPaid) ?? 0,
            paid.Where(x => x.At >= monthStart).Sum(x => x.AmountPaid),
            await openPremiums.CountAsync(), await openPremiums.SumAsync(p => (decimal?)p.Amount) ?? 0,
            await _db.PremiumPayments.CountAsync(p => p.Status == PremiumStatus.Overdue),
            claimStatus.Sum(x => x.Count), ClaimCount("Submitted", "UnderReview", "Recommended"), ClaimCount("Approved", "Paid"),
            ClaimCount("Rejected"),
            await _db.ClaimPayments.Where(p => p.Status == ClaimPaymentStatus.Paid).SumAsync(p => (decimal?)p.Amount) ?? 0,
            await _db.ClaimPayments.CountAsync(p => p.Status == ClaimPaymentStatus.Pending),
            await _db.BankAccounts.CountAsync(b => !b.IsDeleted && b.Status == VerificationStatus.Pending),
            await _db.Customers.CountAsync(c => c.KycStatus == VerificationStatus.Pending),
            await _db.Nominees.CountAsync(n => !n.IsDeleted && n.Status == VerificationStatus.Pending),
            await _db.Complaints.CountAsync(c => c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress),
            await _db.Agents.CountAsync(a => a.Status == AccountStatus.Active),
            await _db.ClaimOfficers.CountAsync(o => o.Status == AccountStatus.Active),
            await _db.Commissions.Where(c => c.Status == CommissionStatus.Pending).SumAsync(c => (decimal?)c.Amount) ?? 0,
            byType, policyStatus, claimStatus, chart,
            recentApps.Select(p => p.ToSummary()).ToList(), recentClaims.Select(c => c.ToSummary()).ToList()));
    }
}

[Route("api/admin/customers")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCustomersController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly FileStorageService _files;
    private readonly CustomerAccountService _accounts;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminCustomersController(AppDbContext db, UserManager<ApplicationUser> users, FileStorageService files,
        CustomerAccountService accounts, AuditService audit, NotificationService notify)
    {
        _db = db; _users = users; _files = files; _accounts = accounts; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminCustomerItem>>> List([FromQuery] PageQuery q, [FromQuery] string? kyc, [FromQuery] int? agentId)
        => Ok(await AdminStats.CustomerPageAsync(_db, q, agentId, kyc));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminCustomerDetailDto>> Get(int id) => Ok(await AdminStats.CustomerDetailAsync(_db, id));

    [HttpPost]
    public async Task<ActionResult<MessageResponse>> Create(StaffCreateCustomerRequest req, [FromQuery] int? agentId)
    {
        if (agentId.HasValue && !await _db.Agents.AnyAsync(a => a.Id == agentId)) throw new AppException("Agent not found.", 404);
        var c = await _accounts.CreateAsync(req, agentId);
        return Ok(new MessageResponse($"Customer {c.CustomerCode} created. A link to set the password was emailed."));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<MessageResponse>> Update(int id, AdminUpdateCustomerRequest req)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        if (req.Phone != c.Phone && await _db.Customers.AnyAsync(x => x.Phone == req.Phone && x.Id != id))
            return ValidationField(nameof(req.Phone), "This mobile number is already used by another customer.");
        var changes = new List<string>();
        if (c.FullName != req.FullName.Trim()) changes.Add($"name '{c.FullName}'→'{req.FullName.Trim()}'");
        if (c.DateOfBirth.Date != req.DateOfBirth!.Value.Date) changes.Add($"DOB {c.DateOfBirth:yyyy-MM-dd}→{req.DateOfBirth:yyyy-MM-dd}");
        c.FullName = req.FullName.Trim();
        c.FullNameBn = string.IsNullOrWhiteSpace(req.FullNameBn) ? null : req.FullNameBn.Trim();
        c.Phone = req.Phone; c.Address = req.Address.Trim(); c.Occupation = req.Occupation.Trim(); c.MonthlyIncome = req.MonthlyIncome;
        c.DateOfBirth = req.DateOfBirth.Value.Date; c.Gender = req.Gender!.Value; c.UpdatedAt = DateTime.UtcNow;
        var user = await _users.FindByIdAsync(c.UserId);
        if (user != null && user.FullName != c.FullName) { user.FullName = c.FullName; await _users.UpdateAsync(user); }
        _audit.Log("Customer.UpdatedByAdmin", nameof(Customer), id.ToString(), changes.Count == 0 ? "contact details" : string.Join("; ", changes));
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Customer updated."));
    }

    [HttpPost("{id:int}/suspend")]
    public Task<ActionResult<MessageResponse>> Suspend(int id, ReasonRequest req) => SetStatus(id, AccountStatus.Suspended, req.Reason);

    [HttpPost("{id:int}/deactivate")]
    public Task<ActionResult<MessageResponse>> Deactivate(int id, ReasonRequest req) => SetStatus(id, AccountStatus.Deactivated, req.Reason);

    [HttpPost("{id:int}/activate")]
    public Task<ActionResult<MessageResponse>> Activate(int id) => SetStatus(id, AccountStatus.Active, null);

    private async Task<ActionResult<MessageResponse>> SetStatus(int id, AccountStatus status, string? reason)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        var user = await _users.FindByIdAsync(c.UserId) ?? throw new AppException("User not found.", 404);
        c.Status = status;
        c.StatusReason = reason;
        c.UpdatedAt = DateTime.UtcNow;
        user.IsActive = status == AccountStatus.Active;
        await _users.UpdateAsync(user);
        if (!user.IsActive) await _users.UpdateSecurityStampAsync(user);
        _audit.Log($"Customer.{status}", nameof(Customer), id.ToString(), reason);
        _notify.Notify(user.Id, status == AccountStatus.Active ? "Account activated" : "Account " + status.ToString().ToLowerInvariant(),
            status == AccountStatus.Active ? "Your account is active again." : $"Your account was {status.ToString().ToLowerInvariant()}. Reason: {reason}",
            null, null, status == AccountStatus.Active ? "success" : "danger", null, sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse(status == AccountStatus.Active ? "Customer activated." : $"Customer {status.ToString().ToLowerInvariant()}."));
    }

    [HttpPost("{id:int}/assign-agent")]
    public async Task<ActionResult<MessageResponse>> AssignAgent(int id, AssignAgentRequest req)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        Agent? agent = null;
        if (req.AgentId.HasValue)
        {
            agent = await _db.Agents.FirstOrDefaultAsync(a => a.Id == req.AgentId) ?? throw new AppException("Agent not found.", 404);
            if (agent.Status != AccountStatus.Active) throw new AppException("This agent is not active.");
        }
        c.AgentId = agent?.Id;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Customer.AgentAssigned", nameof(Customer), id.ToString(), agent?.AgentCode ?? "none");
        if (agent != null)
        {
            _notify.Notify(agent.UserId, "New customer assigned", $"{c.FullName} ({c.CustomerCode}) is now your customer.", null, null, "info", $"/agent/customers/{c.Id}");
            _notify.Notify(c.UserId, "Your insurance agent", $"{agent.FullName} ({agent.Phone}) is now your agent.",
                "আপনার বিমা এজেন্ট", $"{agent.FullName} ({agent.Phone}) এখন আপনার এজেন্ট।", "info", "/app/profile");
        }
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(agent == null ? "Agent removed." : $"Assigned to {agent.FullName}."));
    }

    [HttpGet("{id:int}/nid/{side}")]
    public async Task<IActionResult> Nid(int id, string side)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        _audit.Log("Kyc.DocumentViewed", nameof(Customer), id.ToString(), side);
        await _db.SaveChangesAsync();
        return side == "back"
            ? StoredFile(_files, c.NidBackPath, c.NidBackContentType ?? "image/jpeg", "nid-back")
            : side == "face"
                ? StoredFile(_files, c.FacePhotoPath, "image/jpeg", "face.jpg")
                : StoredFile(_files, c.NidFrontPath, c.NidFrontContentType ?? "image/jpeg", "nid-front");
    }

    /// <summary>Full NID for the identity reviewer (logged).</summary>
    [HttpGet("{id:int}/nid-number")]
    public async Task<ActionResult<object>> NidNumber(int id)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        _audit.Log("Kyc.NidRevealed", nameof(Customer), id.ToString());
        await _db.SaveChangesAsync();
        return Ok(new { nidNumber = c.NidNumber, dateOfBirth = c.DateOfBirth, fullName = c.FullName });
    }

    [HttpPost("{id:int}/kyc/verify")]
    public async Task<ActionResult<MessageResponse>> VerifyKyc(int id)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        if (c.NidFrontPath == null) throw new AppException("The customer has not uploaded NID documents yet.");
        c.KycStatus = VerificationStatus.Verified;
        c.KycNote = null;
        c.KycReviewedAt = DateTime.UtcNow;
        c.KycReviewedById = CurrentUserId;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Kyc.Verified", nameof(Customer), id.ToString(), c.CustomerCode);
        _notify.Notify(c.UserId, "Identity verified", "Your identity is verified. You can now apply for policies and submit claims.",
            "পরিচয় যাচাই সম্পন্ন", "আপনার পরিচয় যাচাই হয়েছে। এখন পলিসির আবেদন ও দাবি জমা দিতে পারবেন।", "success", "/app/identity", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Identity verified."));
    }

    [HttpPost("{id:int}/kyc/reject")]
    public async Task<ActionResult<MessageResponse>> RejectKyc(int id, ReasonRequest req)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        c.KycStatus = VerificationStatus.Rejected;
        c.KycNote = req.Reason;
        c.KycReviewedAt = DateTime.UtcNow;
        c.KycReviewedById = CurrentUserId;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Kyc.Rejected", nameof(Customer), id.ToString(), req.Reason);
        _notify.Notify(c.UserId, "Identity verification rejected", $"Reason: {req.Reason}. Please upload clear documents again.",
            "পরিচয় যাচাই প্রত্যাখ্যাত", $"কারণ: {req.Reason}। অনুগ্রহ করে আবার স্পষ্ট কাগজ আপলোড করুন।", "danger", "/app/identity", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Identity rejected."));
    }

    [HttpPost("{id:int}/reset-face")]
    public async Task<ActionResult<MessageResponse>> ResetFace(int id)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Customer not found.", 404);
        c.FaceDescriptor = null;
        c.FaceEnrolledAt = null;
        c.FacePhotoPath = null;
        _audit.Log("Face.Reset", nameof(Customer), id.ToString());
        _notify.Notify(c.UserId, "Face enrolment reset", "Please enrol your face again on the Identity verification page.",
            "মুখ নিবন্ধন রিসেট", "পরিচয় যাচাই পাতায় আবার মুখ নিবন্ধন করুন।", "warning", "/app/identity");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Face enrolment reset."));
    }
}

[Route("api/admin/identity")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminIdentityController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;

    public AdminIdentityController(AppDbContext db, FileStorageService files, AuditService audit)
    {
        _db = db; _files = files; _audit = audit;
    }

    /// <summary>KYC queue. status: Pending (default), Verified, Rejected, NotSubmitted or "all".</summary>
    [HttpGet("kyc")]
    public async Task<ActionResult<PagedResult<AdminKycItem>>> Kyc([FromQuery] PageQuery q)
    {
        var query = _db.Customers.AsQueryable();
        if (q.Status != "all")
        {
            var st = Enum.TryParse<VerificationStatus>(q.Status, true, out var s) ? s : VerificationStatus.Pending;
            query = query.Where(c => c.KycStatus == st);
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(c => c.FullName.Contains(s) || (c.CustomerCode != null && c.CustomerCode.Contains(s)) || c.NidNumber == s);
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderBy(c => c.KycSubmittedAt ?? c.CreatedAt).Skip(skip).Take(take)
            .Select(c => new AdminKycItem(c.Id, c.CustomerCode, c.FullName, c.User!.Email ?? string.Empty, c.NidNumber, c.DateOfBirth, c.Phone,
                c.KycStatus, c.KycNote, c.KycSubmittedAt, c.KycReviewedAt, c.NidFrontPath != null, c.NidBackPath != null, c.FaceDescriptor != null,
                c.FaceVerifications.Count()))
            .ToListAsync();
        items = items.Select(i => i with { NidNumber = Mask.Tail(i.NidNumber, 3) }).ToList();
        return Ok(new PagedResult<AdminKycItem>(items, total, q.Page, q.PageSize));
    }

    [HttpGet("faces")]
    public async Task<ActionResult<PagedResult<AdminFaceItem>>> Faces([FromQuery] PageQuery q, [FromQuery] int? customerId)
    {
        var query = _db.FaceVerifications.AsQueryable();
        if (customerId.HasValue) query = query.Where(f => f.CustomerId == customerId);
        if (Enum.TryParse<VerificationStatus>(q.Status, true, out var st)) query = query.Where(f => f.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(f => f.Customer!.FullName.Contains(s) || (f.Customer.CustomerCode != null && f.Customer.CustomerCode.Contains(s)));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(f => f.SubmittedAt).Skip(skip).Take(take)
            .Select(f => new AdminFaceItem(f.Id, f.CustomerId, f.Customer!.FullName, f.Customer.CustomerCode, f.Purpose, f.Status, f.Method,
                f.MatchDistance, f.LivenessPassed, f.RejectionReason, f.SubmittedAt, f.ReviewedAt)).ToListAsync();
        return Ok(new PagedResult<AdminFaceItem>(items, total, q.Page, q.PageSize));
    }

    [HttpGet("faces/{id:int}/photo")]
    public async Task<IActionResult> FacePhoto(int id)
    {
        var f = await _db.FaceVerifications.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Not found.", 404);
        return StoredFile(_files, f.PhotoPath, f.PhotoContentType, "face.jpg");
    }

    /// <summary>Manual override of an AI face check (e.g. a correct person failed because of poor light).</summary>
    [HttpPost("faces/{id:int}/approve")]
    public async Task<ActionResult<MessageResponse>> ApproveFace(int id)
    {
        var f = await _db.FaceVerifications.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Not found.", 404);
        f.Status = VerificationStatus.Verified;
        f.Method = "Manual";
        f.RejectionReason = null;
        f.ReviewedAt = DateTime.UtcNow;
        f.ReviewedById = CurrentUserId;
        _audit.Log("Face.ManualApproved", nameof(FaceVerification), id.ToString());
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Face check approved."));
    }

    [HttpPost("faces/{id:int}/reject")]
    public async Task<ActionResult<MessageResponse>> RejectFace(int id, ReasonRequest req)
    {
        var f = await _db.FaceVerifications.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Not found.", 404);
        f.Status = VerificationStatus.Rejected;
        f.Method = "Manual";
        f.RejectionReason = req.Reason;
        f.ReviewedAt = DateTime.UtcNow;
        f.ReviewedById = CurrentUserId;
        _audit.Log("Face.ManualRejected", nameof(FaceVerification), id.ToString(), req.Reason);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Face check rejected."));
    }
}

[Route("api/admin/agents")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminAgentsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminAgentsController(AppDbContext db, UserManager<ApplicationUser> users, AuditService audit, NotificationService notify)
    {
        _db = db; _users = users; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<AgentDto>>> List([FromQuery] string? search, [FromQuery] string? status)
    {
        var q = _db.Agents.AsQueryable();
        if (Enum.TryParse<AccountStatus>(status, true, out var st)) q = q.Where(a => a.Status == st);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(a => a.FullName.Contains(s) || a.Region.Contains(s) || (a.AgentCode != null && a.AgentCode.Contains(s)));
        }
        var agents = await q.OrderBy(a => a.FullName).ToListAsync();
        return Ok(await AdminStats.AgentDtosAsync(_db, agents));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AgentDto>> Get(int id)
    {
        var a = await _db.Agents.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Agent not found.", 404);
        return Ok(await AdminStats.AgentDtoAsync(_db, a));
    }

    [HttpPost]
    public async Task<ActionResult<AgentDto>> Create(CreateAgentRequest req)
    {
        var user = await StaffAccounts.CreateUserAsync(_users, req.Email, req.FullName, req.Phone, req.Password, Roles.Agent, ModelState);
        if (user == null) return ValidationProblem(ModelState);
        var agent = new Agent
        {
            UserId = user.Id, FullName = user.FullName, Phone = req.Phone, Region = req.Region.Trim(),
            LicenseNumber = string.IsNullOrWhiteSpace(req.LicenseNumber) ? null : req.LicenseNumber.Trim(), CommissionRatePercent = req.CommissionRatePercent
        };
        _db.Agents.Add(agent);
        await _db.SaveChangesAsync();
        agent.AgentCode = Numbering.Code("AGT", agent.Id);
        _audit.Log("Agent.Created", nameof(Agent), agent.Id.ToString(), $"{agent.AgentCode} {user.Email}");
        _notify.Notify(user.Id, "Welcome, agent", $"Your agent number is {agent.AgentCode}. Sign in on the agent login.", null, null, "success", "/agent/dashboard");
        await _db.SaveChangesAsync();
        return Ok(await AdminStats.AgentDtoAsync(_db, agent));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<AgentDto>> Update(int id, UpdateAgentRequest req)
    {
        var a = await _db.Agents.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Agent not found.", 404);
        var details = a.CommissionRatePercent != req.CommissionRatePercent ? $"commission {a.CommissionRatePercent}%→{req.CommissionRatePercent}%" : "details";
        a.FullName = req.FullName.Trim(); a.Phone = req.Phone; a.Region = req.Region.Trim();
        a.LicenseNumber = string.IsNullOrWhiteSpace(req.LicenseNumber) ? null : req.LicenseNumber.Trim();
        a.CommissionRatePercent = req.CommissionRatePercent;
        var user = await _users.FindByIdAsync(a.UserId);
        if (user != null) { user.FullName = a.FullName; user.PhoneNumber = a.Phone; await _users.UpdateAsync(user); }
        _audit.Log("Agent.Updated", nameof(Agent), id.ToString(), details);
        await _db.SaveChangesAsync();
        return Ok(await AdminStats.AgentDtoAsync(_db, a));
    }

    [HttpPost("{id:int}/toggle-active")]
    public async Task<ActionResult<MessageResponse>> Toggle(int id)
    {
        var a = await _db.Agents.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Agent not found.", 404);
        var user = await _users.FindByIdAsync(a.UserId) ?? throw new AppException("User not found.", 404);
        a.Status = a.Status == AccountStatus.Active ? AccountStatus.Suspended : AccountStatus.Active;
        user.IsActive = a.Status == AccountStatus.Active;
        await _users.UpdateAsync(user);
        _audit.Log(user.IsActive ? "Agent.Activated" : "Agent.Suspended", nameof(Agent), id.ToString(), a.AgentCode);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(user.IsActive ? "Agent activated." : "Agent suspended."));
    }
}

[Route("api/admin/claim-officers")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminOfficersController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AuditService _audit;

    public AdminOfficersController(AppDbContext db, UserManager<ApplicationUser> users, AuditService audit)
    {
        _db = db; _users = users; _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ClaimOfficerDto>>> List()
    {
        var list = await _db.ClaimOfficers.OrderBy(o => o.FullName).ToListAsync();
        var result = new List<ClaimOfficerDto>();
        foreach (var o in list) result.Add(await AdminStats.OfficerDtoAsync(_db, o));
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<ClaimOfficerDto>> Create(CreateOfficerRequest req)
    {
        var user = await StaffAccounts.CreateUserAsync(_users, req.Email, req.FullName, req.Phone, req.Password, Roles.ClaimOfficer, ModelState);
        if (user == null) return ValidationProblem(ModelState);
        var o = new ClaimOfficer { UserId = user.Id, FullName = user.FullName, Phone = req.Phone, Department = req.Department.Trim(), ApprovalLimit = req.ApprovalLimit };
        _db.ClaimOfficers.Add(o);
        await _db.SaveChangesAsync();
        o.OfficerCode = Numbering.Code("CO", o.Id);
        _audit.Log("ClaimOfficer.Created", nameof(ClaimOfficer), o.Id.ToString(), $"{o.OfficerCode} {user.Email} limit {o.ApprovalLimit:N0}");
        await _db.SaveChangesAsync();
        return Ok(await AdminStats.OfficerDtoAsync(_db, o));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ClaimOfficerDto>> Update(int id, UpdateOfficerRequest req)
    {
        var o = await _db.ClaimOfficers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Claim officer not found.", 404);
        var details = o.ApprovalLimit != req.ApprovalLimit ? $"limit {o.ApprovalLimit:N0}→{req.ApprovalLimit:N0}" : "details";
        o.FullName = req.FullName.Trim(); o.Phone = req.Phone; o.Department = req.Department.Trim(); o.ApprovalLimit = req.ApprovalLimit;
        var user = await _users.FindByIdAsync(o.UserId);
        if (user != null) { user.FullName = o.FullName; user.PhoneNumber = o.Phone; await _users.UpdateAsync(user); }
        _audit.Log("ClaimOfficer.Updated", nameof(ClaimOfficer), id.ToString(), details);
        await _db.SaveChangesAsync();
        return Ok(await AdminStats.OfficerDtoAsync(_db, o));
    }

    [HttpPost("{id:int}/toggle-active")]
    public async Task<ActionResult<MessageResponse>> Toggle(int id)
    {
        var o = await _db.ClaimOfficers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new AppException("Claim officer not found.", 404);
        var user = await _users.FindByIdAsync(o.UserId) ?? throw new AppException("User not found.", 404);
        o.Status = o.Status == AccountStatus.Active ? AccountStatus.Suspended : AccountStatus.Active;
        user.IsActive = o.Status == AccountStatus.Active;
        await _users.UpdateAsync(user);
        _audit.Log(user.IsActive ? "ClaimOfficer.Activated" : "ClaimOfficer.Suspended", nameof(ClaimOfficer), id.ToString(), o.OfficerCode);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(user.IsActive ? "Officer activated." : "Officer suspended."));
    }
}

public static class StaffAccounts
{
    /// <summary>Creates an Identity user with one role. Returns null and fills ModelState when validation fails.</summary>
    public static async Task<ApplicationUser?> CreateUserAsync(UserManager<ApplicationUser> users, string email, string fullName, string? phone,
        string password, string role, Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelState)
    {
        var e = email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(e) != null)
        {
            modelState.AddModelError("Email", "An account with this email already exists.");
            return null;
        }
        var user = new ApplicationUser { UserName = e, Email = e, EmailConfirmed = true, FullName = fullName.Trim(), PhoneNumber = phone };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            foreach (var err in result.Errors) modelState.AddModelError("Password", err.Description);
            return null;
        }
        await users.AddToRoleAsync(user, role);
        return user;
    }
}

[Route("api/admin/users")]
[Authorize(Policy = Policies.SuperAdminOnly)]
public class AdminUsersController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AuditService _audit;

    public AdminUsersController(AppDbContext db, UserManager<ApplicationUser> users, AuditService audit)
    {
        _db = db; _users = users; _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<AdminUserDto>>> List()
    {
        var admins = await _users.GetUsersInRoleAsync(Roles.Admin);
        var supers = await _users.GetUsersInRoleAsync(Roles.SuperAdmin);
        var all = admins.Concat(supers).DistinctBy(u => u.Id).OrderBy(u => u.CreatedAt).ToList();
        var result = new List<AdminUserDto>();
        foreach (var u in all)
            result.Add(new AdminUserDto(u.Id, u.Email ?? string.Empty, u.FullName, await _users.GetRolesAsync(u), u.IsActive, u.CreatedAt, u.LastLoginAt));
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<AdminUserDto>> Create(CreateAdminRequest req)
    {
        var user = await StaffAccounts.CreateUserAsync(_users, req.Email, req.FullName, null, req.Password, Roles.Admin, ModelState);
        if (user == null) return ValidationProblem(ModelState);
        if (req.Role == Roles.SuperAdmin) await _users.AddToRoleAsync(user, Roles.SuperAdmin);
        _audit.Log("AdminUser.Created", "User", user.Id, $"{user.Email} ({req.Role})");
        await _db.SaveChangesAsync();
        return Ok(new AdminUserDto(user.Id, user.Email!, user.FullName, await _users.GetRolesAsync(user), true, user.CreatedAt, null));
    }

    [HttpPost("{id}/role")]
    public async Task<ActionResult<MessageResponse>> ChangeRole(string id, ChangeRoleRequest req)
    {
        if (id == CurrentUserId) throw new AppException("You cannot change your own role.");
        var user = await _users.FindByIdAsync(id) ?? throw new AppException("User not found.", 404);
        var roles = await _users.GetRolesAsync(user);
        if (!roles.Contains(Roles.Admin) && !roles.Contains(Roles.SuperAdmin)) throw new AppException("This is not an administrator account.");
        if (req.Role == Roles.SuperAdmin && !roles.Contains(Roles.SuperAdmin)) await _users.AddToRoleAsync(user, Roles.SuperAdmin);
        if (req.Role == Roles.Admin && roles.Contains(Roles.SuperAdmin))
        {
            if ((await _users.GetUsersInRoleAsync(Roles.SuperAdmin)).Count(u => u.IsActive) <= 1) throw new AppException("At least one active super admin is required.");
            await _users.RemoveFromRoleAsync(user, Roles.SuperAdmin);
        }
        if (!roles.Contains(Roles.Admin)) await _users.AddToRoleAsync(user, Roles.Admin);
        await _users.UpdateSecurityStampAsync(user);
        _audit.Log("AdminUser.RoleChanged", "User", id, $"{user.Email} -> {req.Role}");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Role updated. The user must sign in again to use it."));
    }

    [HttpPost("{id}/toggle-active")]
    public async Task<ActionResult<MessageResponse>> ToggleActive(string id)
    {
        if (id == CurrentUserId) throw new AppException("You cannot deactivate your own account.");
        var user = await _users.FindByIdAsync(id) ?? throw new AppException("User not found.", 404);
        user.IsActive = !user.IsActive;
        await _users.UpdateAsync(user);
        _audit.Log(user.IsActive ? "AdminUser.Activated" : "AdminUser.Deactivated", "User", id, user.Email);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(user.IsActive ? "Account activated." : "Account deactivated."));
    }
}

/// <summary>Any admin can email a password-reset link to any user (customer, agent, officer).</summary>
[Route("api/admin/accounts")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminAccountsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly EmailService _email;
    private readonly AuditService _audit;

    public AdminAccountsController(AppDbContext db, UserManager<ApplicationUser> users, EmailService email, AuditService audit)
    {
        _db = db; _users = users; _email = email; _audit = audit;
    }

    [HttpPost("{userId}/send-password-reset")]
    public async Task<ActionResult<MessageResponse>> SendReset(string userId)
    {
        var user = await _users.FindByIdAsync(userId) ?? throw new AppException("User not found.", 404);
        if (await _users.IsInRoleAsync(user, Roles.SuperAdmin) && !User.IsInRole(Roles.SuperAdmin))
            throw new AppException("Only a super admin can reset a super admin's password.", 403);
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var link = $"{_email.Settings.FrontendUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";
        await _email.SendAsync(user.Email!, "Reset your Smart Pension password",
            $"Dear {user.FullName},\n\nAn administrator sent you a link to set a new password:\n{link}\n\nSmart Pension");
        _audit.Log("Auth.PasswordResetSentByAdmin", "User", userId, user.Email);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse($"A password reset link was sent to {user.Email}."));
    }

    [HttpPost("{userId}/unlock")]
    public async Task<ActionResult<MessageResponse>> Unlock(string userId)
    {
        var user = await _users.FindByIdAsync(userId) ?? throw new AppException("User not found.", 404);
        await _users.SetLockoutEndDateAsync(user, null);
        await _users.ResetAccessFailedCountAsync(user);
        _audit.Log("Auth.Unlocked", "User", userId, user.Email);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Account unlocked."));
    }
}

[Route("api/admin/audit-logs")]
[Authorize(Policy = Policies.AdminOnly)]
public class AuditLogsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    public AuditLogsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> List([FromQuery] PageQuery q, [FromQuery] string? action,
        [FromQuery] string? entityType, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var query = _db.AuditLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action.StartsWith(action));
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);
        if (from.HasValue) query = query.Where(a => a.CreatedAt >= from.Value.Date);
        if (to.HasValue) query = query.Where(a => a.CreatedAt < to.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(a => (a.UserEmail != null && a.UserEmail.Contains(s)) || a.Action.Contains(s)
                || (a.Details != null && a.Details.Contains(s)) || (a.EntityId != null && a.EntityId == s));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(a => a.CreatedAt).Skip(skip).Take(take)
            .Select(a => new AuditLogDto(a.Id, a.UserEmail, a.UserRole, a.Action, a.EntityType, a.EntityId, a.Details, a.IpAddress, a.CreatedAt))
            .ToListAsync();
        return Ok(new PagedResult<AuditLogDto>(items, total, q.Page, q.PageSize));
    }

    [HttpGet("actions")]
    public async Task<ActionResult<IEnumerable<string>>> Actions()
        => Ok(await _db.AuditLogs.Select(a => a.Action).Distinct().OrderBy(a => a).Take(300).ToListAsync());
}

[Route("api/admin/settings")]
[Authorize(Policy = Policies.AdminOnly)]
public class SettingsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public SettingsController(AppDbContext db, AuditService audit)
    {
        _db = db; _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<SettingDto>>> List()
        => Ok(await _db.SystemSettings.OrderBy(s => s.Group).ThenBy(s => s.Key)
            .Select(s => new SettingDto(s.Key, s.Value, s.Description, s.Group, s.UpdatedAt)).ToListAsync());

    [HttpPut]
    [Authorize(Policy = Policies.SuperAdminOnly)]
    public async Task<ActionResult<IEnumerable<SettingDto>>> Update(UpdateSettingsRequest req)
    {
        foreach (var (key, raw) in req.Values)
        {
            var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key);
            if (setting == null) { ModelState.AddModelError(key, "Unknown setting."); continue; }
            var value = (raw ?? string.Empty).Trim();
            if (SettingsService.NumericRanges.TryGetValue(key, out var range))
            {
                if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) || d < range.Min || d > range.Max)
                {
                    ModelState.AddModelError(key, $"Must be a number between {range.Min} and {range.Max}.");
                    continue;
                }
            }
            else if (SettingsService.BooleanKeys.Contains(key))
            {
                if (!bool.TryParse(value, out var b)) { ModelState.AddModelError(key, "Must be true or false."); continue; }
                value = b ? "true" : "false";
            }
            else if (value.Length > 200) { ModelState.AddModelError(key, "Value is too long."); continue; }

            if (setting.Value != value)
            {
                _audit.Log("Settings.Updated", nameof(SystemSetting), key, $"'{setting.Value}' -> '{value}'");
                setting.Value = value;
                setting.UpdatedAt = DateTime.UtcNow;
            }
        }
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        await _db.SaveChangesAsync();
        return await List();
    }
}
