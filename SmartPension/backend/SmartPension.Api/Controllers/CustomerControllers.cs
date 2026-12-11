using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

[Route("api/customer")]
[Authorize(Policy = Policies.CustomerOnly)]
public class CustomerController : CustomerControllerBase
{
    private readonly AuditService _audit;
    public CustomerController(AppDbContext db, AuditService audit) : base(db) => _audit = audit;

    /// <summary>The pensioner registry record this account was opened from (404 when the account is not linked to one).</summary>
    [HttpGet("pension-record")]
    public async Task<ActionResult<PensionRecordDto>> GetPensionRecord()
    {
        var c = await Db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == CurrentUserId)
            ?? throw new AppException("Customer profile not found.", 404);
        var r = c.PensionId == null ? null : await Db.PensionRecords.AsNoTracking().FirstOrDefaultAsync(x => x.PensionId == c.PensionId);
        if (r == null) throw new AppException("This account is not linked to a pension record.", 404);
        return Ok(RegistryService.ToDto(r, c.CustomerCode));
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<CustomerDashboardDto>> Dashboard()
    {
        var c = await Db.Customers.Include(x => x.Agent).FirstOrDefaultAsync(x => x.UserId == CurrentUserId)
            ?? throw new AppException("Customer profile not found.", 404);
        var user = await Db.Users.Where(u => u.Id == c.UserId).Select(u => new { u.Email, u.EmailConfirmed }).FirstAsync();
        var now = DateTime.UtcNow;

        var policies = await Db.Policies.WithSummary().Where(p => p.CustomerId == c.Id).OrderByDescending(p => p.AppliedAt).ToListAsync();
        var openPremiums = await Db.PremiumPayments.WithSummary()
            .Where(p => p.Policy!.CustomerId == c.Id && (p.Status == PremiumStatus.Pending || p.Status == PremiumStatus.Overdue)
                && (p.Policy.Status == PolicyStatus.Active || p.Policy.Status == PolicyStatus.Approved || p.Policy.Status == PolicyStatus.Lapsed))
            .OrderBy(p => p.DueDate).Take(50).ToListAsync();
        var upcoming = openPremiums.Select(p => p.ToDto(now)).ToList();
        var overdue = upcoming.Where(p => p.Status == PremiumStatus.Overdue).ToList();
        var claims = await Db.Claims.WithSummary().Where(x => x.CustomerId == c.Id).OrderByDescending(x => x.SubmittedAt).Take(5).ToListAsync();
        var openClaims = await Db.Claims.CountAsync(x => x.CustomerId == c.Id && (x.Status == ClaimStatus.Submitted
            || x.Status == ClaimStatus.UnderReview || x.Status == ClaimStatus.Recommended || x.Status == ClaimStatus.Approved));
        var claimsPaid = await Db.ClaimPayments.Where(x => x.Claim!.CustomerId == c.Id && x.Status == ClaimPaymentStatus.Paid)
            .SumAsync(x => (decimal?)x.Amount) ?? 0;
        var unread = await Db.Notifications.CountAsync(n => n.UserId == c.UserId && !n.IsRead);
        var nominees = await Db.Nominees.CountAsync(n => n.CustomerId == c.Id && !n.IsDeleted);
        var banks = await Db.BankAccounts.Where(b => b.CustomerId == c.Id && !b.IsDeleted).Select(b => b.Status).ToListAsync();
        var bankState = banks.Count == 0 ? "None" : banks.Contains(VerificationStatus.Verified) ? "Verified"
            : banks.Contains(VerificationStatus.Pending) ? "Pending" : "Rejected";

        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-11);
        var paid = await Db.PremiumPayments.Where(p => p.Policy!.CustomerId == c.Id && p.Status == PremiumStatus.Paid && p.PaidAt >= start)
            .Select(p => new { At = p.PaidAt!.Value, p.AmountPaid }).ToListAsync();
        var received = await Db.ClaimPayments.Where(p => p.Claim!.CustomerId == c.Id && p.Status == ClaimPaymentStatus.Paid && p.PaidAt >= start)
            .Select(p => new { At = p.PaidAt!.Value, p.Amount }).ToListAsync();
        var chart = Enumerable.Range(0, 12).Select(i =>
        {
            var m = start.AddMonths(i);
            return new ChartPoint(m.ToString("MMM yy", CultureInfo.InvariantCulture), m.Year, m.Month,
                paid.Where(x => x.At.Year == m.Year && x.At.Month == m.Month).Sum(x => x.AmountPaid),
                received.Where(x => x.At.Year == m.Year && x.At.Month == m.Month).Sum(x => x.Amount));
        }).ToList();
        var paidThisYear = await Db.PremiumPayments.Where(p => p.Policy!.CustomerId == c.Id && p.Status == PremiumStatus.Paid && p.PaidAt!.Value.Year == now.Year)
            .SumAsync(p => (decimal?)p.AmountPaid) ?? 0;

        var active = policies.Where(p => p.Status == PolicyStatus.Active).ToList();
        return Ok(new CustomerDashboardDto(c.ToProfileDto(user.Email ?? string.Empty, user.EmailConfirmed), active.Count,
            active.Sum(p => p.CoverageAmount), policies.Count(p => p.Status == PolicyStatus.Pending), upcoming.FirstOrDefault(),
            overdue.Count, overdue.Sum(p => p.AmountDue), openClaims, claimsPaid, paidThisYear, unread, nominees, bankState,
            policies.Where(p => p.Status is PolicyStatus.Active or PolicyStatus.Approved or PolicyStatus.Pending or PolicyStatus.Lapsed)
                .Take(6).Select(p => p.ToSummary()).ToList(),
            upcoming.Take(5).ToList(), claims.Select(x => x.ToSummary()).ToList(), chart));
    }

    [HttpGet("profile")]
    public async Task<ActionResult<CustomerProfileDto>> Profile()
    {
        var c = await Db.Customers.Include(x => x.Agent).FirstOrDefaultAsync(x => x.UserId == CurrentUserId)
            ?? throw new AppException("Customer profile not found.", 404);
        var u = await Db.Users.Where(x => x.Id == c.UserId).Select(x => new { x.Email, x.EmailConfirmed }).FirstAsync();
        return Ok(c.ToProfileDto(u.Email ?? string.Empty, u.EmailConfirmed));
    }

    [HttpPut("profile")]
    public async Task<ActionResult<CustomerProfileDto>> UpdateProfile(UpdateCustomerProfileRequest req)
    {
        var c = await Db.Customers.Include(x => x.Agent).FirstOrDefaultAsync(x => x.UserId == CurrentUserId)
            ?? throw new AppException("Customer profile not found.", 404);
        if (req.Phone != c.Phone && await Db.Customers.AnyAsync(x => x.Phone == req.Phone && x.Id != c.Id))
            return ValidationField(nameof(req.Phone), "This mobile number is already used by another account.");
        c.Phone = req.Phone;
        c.Address = req.Address.Trim();
        c.Occupation = req.Occupation.Trim();
        c.MonthlyIncome = req.MonthlyIncome;
        c.FullNameBn = string.IsNullOrWhiteSpace(req.FullNameBn) ? null : req.FullNameBn.Trim();
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Customer.ProfileUpdated", nameof(Customer), c.Id.ToString());
        await Db.SaveChangesAsync();
        var u = await Db.Users.Where(x => x.Id == c.UserId).Select(x => new { x.Email, x.EmailConfirmed }).FirstAsync();
        return Ok(c.ToProfileDto(u.Email ?? string.Empty, u.EmailConfirmed));
    }
}

[Route("api/customer/policies")]
[Authorize(Policy = Policies.CustomerOnly)]
public class CustomerPoliciesController : CustomerControllerBase
{
    private readonly PolicyService _policies;
    private readonly DetailBuilder _details;
    private readonly FileStorageService _files;
    private readonly PdfService _pdf;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public CustomerPoliciesController(AppDbContext db, PolicyService policies, DetailBuilder details, FileStorageService files,
        PdfService pdf, AuditService audit, NotificationService notify) : base(db)
    {
        _policies = policies; _details = details; _files = files; _pdf = pdf; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<PolicySummaryDto>>> List([FromQuery] string? status)
    {
        var c = await GetCustomerAsync();
        var q = Db.Policies.WithSummary().Where(p => p.CustomerId == c.Id);
        if (ParseEnum<PolicyStatus>(status) is { } st) q = q.Where(p => p.Status == st);
        var list = await q.OrderByDescending(p => p.AppliedAt).ToListAsync();
        return Ok(list.Select(p => p.ToSummary()));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PolicyDetailDto>> Get(int id)
    {
        var c = await GetCustomerAsync();
        return Ok(await _details.PolicyAsync(id, p => p.CustomerId == c.Id));
    }

    [HttpPost]
    public async Task<ActionResult<PolicySummaryDto>> Apply(ApplyPolicyRequest req)
    {
        var c = await GetCustomerAsync();
        var policy = await _policies.ApplyAsync(c, req, CurrentUserId, null);
        await _notify.FlushEmailsAsync();
        var loaded = await Db.Policies.WithSummary().FirstAsync(p => p.Id == policy.Id);
        return Ok(loaded.ToSummary());
    }

    [HttpPost("{id:int}/documents")]
    [RequestSizeLimit(26 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<IEnumerable<DocumentDto>>> Upload(int id, [FromForm] List<IFormFile> files, [FromForm] string? documentType)
    {
        var c = await GetCustomerAsync();
        var policy = await Db.Policies.FirstOrDefaultAsync(p => p.Id == id && p.CustomerId == c.Id) ?? throw new AppException("Policy not found.", 404);
        if (policy.Status is PolicyStatus.Cancelled or PolicyStatus.Rejected or PolicyStatus.Expired)
            throw new AppException("Documents cannot be added to this policy any more.");
        if (files.Count == 0) throw new AppException("Please choose at least one file.");
        if (files.Count > 5) throw new AppException("Upload up to 5 files at a time.");
        if (await Db.PolicyDocuments.CountAsync(d => d.PolicyId == id) + files.Count > 20) throw new AppException("A policy can have up to 20 documents.");

        var added = new List<PolicyDocument>();
        foreach (var file in files)
        {
            var (path, type) = await _files.SaveDocumentAsync(file, "policy");
            var doc = new PolicyDocument
            {
                PolicyId = id, DocumentType = string.IsNullOrWhiteSpace(documentType) ? "Supporting" : documentType.Trim()[..Math.Min(60, documentType.Trim().Length)],
                FileName = FileStorageService.SafeName(file.FileName), FilePath = path, ContentType = type, SizeBytes = file.Length,
                UploadedById = CurrentUserId
            };
            Db.PolicyDocuments.Add(doc);
            added.Add(doc);
        }
        _audit.Log("Policy.DocumentsUploaded", nameof(Policy), id.ToString(), $"{files.Count} file(s)");
        await Db.SaveChangesAsync();
        return Ok(added.Select(d => d.ToDto()));
    }

    [HttpGet("{id:int}/documents/{docId:int}")]
    public async Task<IActionResult> Document(int id, int docId)
    {
        var c = await GetCustomerAsync();
        var doc = await Db.PolicyDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.PolicyId == id && d.Policy!.CustomerId == c.Id)
            ?? throw new AppException("Document not found.", 404);
        return StoredFile(_files, doc.FilePath, doc.ContentType, doc.FileName);
    }

    [HttpGet("{id:int}/certificate")]
    public async Task<IActionResult> Certificate(int id)
    {
        var c = await GetCustomerAsync();
        var d = await _details.PolicyAsync(id, p => p.CustomerId == c.Id);
        if (d.Policy.Status is not (PolicyStatus.Active or PolicyStatus.Expired or PolicyStatus.Approved or PolicyStatus.Lapsed))
            throw new AppException("The policy document is available once the policy is approved.");
        _audit.Log("Policy.DocumentDownloaded", nameof(Policy), id.ToString());
        await Db.SaveChangesAsync();
        return File(_pdf.PolicyCertificate(d), "application/pdf", $"{d.Policy.PolicyNumber}.pdf");
    }

    [HttpPost("{id:int}/renew")]
    public async Task<ActionResult<PolicySummaryDto>> Renew(int id)
    {
        var c = await GetCustomerAsync();
        var policy = await _policies.LoadAsync(id);
        if (policy.CustomerId != c.Id) throw new AppException("Policy not found.", 404);
        var renewed = await _policies.RenewAsync(policy, CurrentUserId);
        await _notify.FlushEmailsAsync();
        var loaded = await Db.Policies.WithSummary().FirstAsync(p => p.Id == renewed.Id);
        return Ok(loaded.ToSummary());
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<MessageResponse>> Cancel(int id, ReasonRequest req)
    {
        var c = await GetCustomerAsync();
        var policy = await _policies.LoadAsync(id);
        if (policy.CustomerId != c.Id) throw new AppException("Policy not found.", 404);
        await _policies.CancelAsync(policy, req.Reason, byCustomer: true);
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Your policy has been cancelled."));
    }
}

[Route("api/customer/premiums")]
[Authorize(Policy = Policies.CustomerOnly)]
public class CustomerPremiumsController : CustomerControllerBase
{
    private readonly PolicyService _policies;
    private readonly PaymentGatewaySandbox _gateway;
    private readonly PdfService _pdf;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public CustomerPremiumsController(AppDbContext db, PolicyService policies, PaymentGatewaySandbox gateway, PdfService pdf,
        AuditService audit, NotificationService notify) : base(db)
    {
        _policies = policies; _gateway = gateway; _pdf = pdf; _audit = audit; _notify = notify;
    }

    /// <summary>status: open (pending + overdue), Paid, Pending, Overdue, Cancelled or empty for all.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<PremiumDto>>> List([FromQuery] PageQuery q, [FromQuery] int? policyId)
    {
        var c = await GetCustomerAsync();
        var query = Db.PremiumPayments.WithSummary().Where(p => p.Policy!.CustomerId == c.Id);
        if (policyId is > 0) query = query.Where(p => p.PolicyId == policyId);
        if (string.Equals(q.Status, "open", StringComparison.OrdinalIgnoreCase))
            query = query.Where(p => (p.Status == PremiumStatus.Pending || p.Status == PremiumStatus.Overdue)
                && (p.Policy!.Status == PolicyStatus.Active || p.Policy.Status == PolicyStatus.Approved || p.Policy.Status == PolicyStatus.Lapsed));
        else if (ParseEnum<PremiumStatus>(q.Status) is { } st) query = query.Where(p => p.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(p => p.Policy!.PolicyNumber!.Contains(s) || (p.InvoiceNumber != null && p.InvoiceNumber.Contains(s))
                || (p.ReceiptNumber != null && p.ReceiptNumber.Contains(s)) || (p.TransactionId != null && p.TransactionId.Contains(s)));
        }
        var paidView = q.Status == nameof(PremiumStatus.Paid);
        query = paidView ? query.OrderByDescending(p => p.PaidAt) : query.OrderBy(p => p.DueDate).ThenBy(p => p.InstallmentNumber);
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var now = DateTime.UtcNow;
        var items = await query.Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<PremiumDto>(items.Select(p => p.ToDto(now)).ToList(), total, q.Page, q.PageSize));
    }

    /// <summary>Pays one instalment through the sandbox gateway (no real money moves).</summary>
    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<PaymentResultDto>> Pay(int id, PayPremiumRequest req)
    {
        var c = await GetCustomerAsync();
        var premium = await Db.PremiumPayments.WithSummary().FirstOrDefaultAsync(p => p.Id == id && p.Policy!.CustomerId == c.Id)
            ?? throw new AppException("Premium not found.", 404);
        var due = premium.ToDto();
        if (premium.Status is not (PremiumStatus.Pending or PremiumStatus.Overdue)) throw new AppException("This premium is not payable.");
        var (ok, reference, error) = _gateway.Charge(req.Method!.Value, due.AmountDue, req.Account);
        if (!ok)
        {
            _audit.Log("Premium.PaymentFailed", nameof(PremiumPayment), id.ToString(), $"{req.Method}: {error}");
            await Db.SaveChangesAsync();
            throw new AppException(error ?? "The payment was declined.", StatusCodes.Status402PaymentRequired);
        }
        var paid = await _policies.RecordPaymentAsync(id, req.Method.Value, reference, CurrentUserId, "Online (sandbox)", c.Id);
        await _notify.FlushEmailsAsync();
        var reloaded = await Db.PremiumPayments.WithSummary().FirstAsync(p => p.Id == paid.Id);
        return Ok(new PaymentResultDto($"Payment successful. Receipt {paid.ReceiptNumber}.", reloaded.ToDto(), reloaded.Policy!.Status));
    }

    [HttpGet("{id:int}/invoice")]
    public async Task<IActionResult> Invoice(int id)
    {
        var c = await GetCustomerAsync();
        var p = await Db.PremiumPayments.WithSummary().FirstOrDefaultAsync(x => x.Id == id && x.Policy!.CustomerId == c.Id)
            ?? throw new AppException("Premium not found.", 404);
        return File(_pdf.Invoice(p.ToDto(), c.FullName, c.CustomerCode), "application/pdf", $"{p.InvoiceNumber}.pdf");
    }

    [HttpGet("{id:int}/receipt")]
    public async Task<IActionResult> Receipt(int id)
    {
        var c = await GetCustomerAsync();
        var p = await Db.PremiumPayments.WithSummary().FirstOrDefaultAsync(x => x.Id == id && x.Policy!.CustomerId == c.Id)
            ?? throw new AppException("Premium not found.", 404);
        if (p.Status != PremiumStatus.Paid) throw new AppException("A receipt is available after payment.");
        return File(_pdf.Receipt(p.ToDto(), c.FullName, c.CustomerCode), "application/pdf", $"{p.ReceiptNumber}.pdf");
    }
}

public record ClaimOptionPolicy(int PolicyId, string? PolicyNumber, string PlanName, string TypeCode, IReadOnlyList<string> Categories,
    decimal RemainingCoverage, DateTime StartDate, DateTime EndDate, DateTime ClaimsFrom, bool HasOverdue);

public record ClaimOptionsDto(IReadOnlyList<ClaimOptionPolicy> Policies, IReadOnlyList<BankAccountDto> BankAccounts, VerificationStatus KycStatus,
    bool KycRequired);

[Route("api/customer/claims")]
[Authorize(Policy = Policies.CustomerOnly)]
public class CustomerClaimsController : CustomerControllerBase
{
    private readonly ClaimService _claims;
    private readonly DetailBuilder _details;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;
    private readonly SettingsService _settings;

    public CustomerClaimsController(AppDbContext db, ClaimService claims, DetailBuilder details, FileStorageService files,
        AuditService audit, NotificationService notify, SettingsService settings) : base(db)
    {
        _claims = claims; _details = details; _files = files; _audit = audit; _notify = notify; _settings = settings;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ClaimSummaryDto>>> List([FromQuery] string? status)
    {
        var c = await GetCustomerAsync();
        var q = Db.Claims.WithSummary().Where(x => x.CustomerId == c.Id);
        if (ParseEnum<ClaimStatus>(status) is { } st) q = q.Where(x => x.Status == st);
        return Ok((await q.OrderByDescending(x => x.SubmittedAt).ToListAsync()).Select(x => x.ToSummary()));
    }

    /// <summary>What the claim form needs: active policies with their claim types and remaining coverage, and verified bank accounts.</summary>
    [HttpGet("options")]
    public async Task<ActionResult<ClaimOptionsDto>> Options()
    {
        var c = await GetCustomerAsync();
        var policies = await Db.Policies.Include(p => p.InsurancePlan).ThenInclude(p => p!.InsuranceType)
            .Where(p => p.CustomerId == c.Id && p.Status == PolicyStatus.Active).ToListAsync();
        var result = new List<ClaimOptionPolicy>();
        foreach (var p in policies)
        {
            var categories = (p.InsurancePlan!.InsuranceType?.ClaimCategories ?? "General")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var overdue = await Db.PremiumPayments.AnyAsync(x => x.PolicyId == p.Id && x.Status == PremiumStatus.Overdue);
            result.Add(new ClaimOptionPolicy(p.Id, p.PolicyNumber, p.InsurancePlan.Name, p.InsurancePlan.InsuranceType?.Code ?? "",
                categories, await _claims.RemainingCoverageAsync(p), p.StartDate!.Value, p.EndDate!.Value,
                p.StartDate.Value.AddDays(p.InsurancePlan.WaitingPeriodDays), overdue));
        }
        var banks = await Db.BankAccounts.Where(b => b.CustomerId == c.Id && !b.IsDeleted).OrderByDescending(b => b.IsPrimary).ToListAsync();
        return Ok(new ClaimOptionsDto(result, banks.Select(b => b.ToDto()).ToList(), c.KycStatus,
            await _settings.GetBoolAsync(SettingKeys.RequireKycForClaims, true)));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClaimDetailDto>> Get(int id)
    {
        var c = await GetCustomerAsync();
        var detail = await _details.ClaimAsync(id, x => x.CustomerId == c.Id);
        // Customers do not see the officer's internal notes.
        return Ok(detail with { OfficerNotes = null, OfficerApprovalLimit = null, CanDecide = false });
    }

    [HttpPost]
    public async Task<ActionResult<ClaimSummaryDto>> Submit(SubmitClaimRequest req)
    {
        var c = await GetCustomerAsync();
        var policy = await Db.Policies.Include(p => p.InsurancePlan).ThenInclude(p => p!.InsuranceType)
            .FirstOrDefaultAsync(p => p.Id == req.PolicyId && p.CustomerId == c.Id) ?? throw new AppException("Policy not found.", 404);
        await _claims.ValidateNewClaimAsync(c, policy, req);

        var claim = new InsuranceClaim
        {
            PolicyId = policy.Id, CustomerId = c.Id, Category = req.Category.Trim(), IncidentDate = req.IncidentDate!.Value.Date,
            ClaimAmount = Math.Round(req.ClaimAmount, 2), Description = req.Description.Trim(), BankAccountId = req.BankAccountId
        };
        Db.Claims.Add(claim);
        await Db.SaveChangesAsync();
        claim.ClaimNumber = Numbering.Code("CLM", claim.Id);
        _audit.Log("Claim.Submitted", "Claim", claim.Id.ToString(), $"{claim.ClaimNumber} {policy.PolicyNumber} BDT {claim.ClaimAmount:N2}");
        _notify.Notify(c.UserId, "Claim submitted",
            $"Claim {claim.ClaimNumber} for BDT {claim.ClaimAmount:N2} was received. Upload any missing documents and track it on the Claims page.",
            "দাবি জমা হয়েছে", $"দাবি {claim.ClaimNumber} (BDT {claim.ClaimAmount:N2}) গ্রহণ করা হয়েছে। দাবি পাতায় অবস্থা দেখুন।",
            "success", $"/app/claims/{claim.Id}", sendEmail: true);
        await _notify.NotifyRolesAsync(new[] { Roles.ClaimOfficer, Roles.Admin, Roles.SuperAdmin }, "New claim submitted",
            $"{claim.ClaimNumber}: {c.FullName}, {claim.Category}, BDT {claim.ClaimAmount:N2}.", "/officer/claims");
        await Db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        var loaded = await Db.Claims.WithSummary().FirstAsync(x => x.Id == claim.Id);
        return Ok(loaded.ToSummary());
    }

    [HttpPost("{id:int}/documents")]
    [RequestSizeLimit(26 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<IEnumerable<DocumentDto>>> Upload(int id, [FromForm] List<IFormFile> files, [FromForm] string? documentType)
    {
        var c = await GetCustomerAsync();
        var claim = await Db.Claims.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id) ?? throw new AppException("Claim not found.", 404);
        if (claim.Status is not (ClaimStatus.Submitted or ClaimStatus.UnderReview))
            throw new AppException("Documents can only be added while the claim is being reviewed.");
        if (files.Count == 0) throw new AppException("Please choose at least one file.");
        if (files.Count > 5) throw new AppException("Upload up to 5 files at a time.");
        if (await Db.ClaimDocuments.CountAsync(d => d.ClaimId == id) + files.Count > 20) throw new AppException("A claim can have up to 20 documents.");

        var added = new List<ClaimDocument>();
        foreach (var file in files)
        {
            var (path, type) = await _files.SaveDocumentAsync(file, "claim");
            var kind = string.IsNullOrWhiteSpace(documentType) ? "Supporting" : documentType.Trim();
            var doc = new ClaimDocument
            {
                ClaimId = id, DocumentType = kind.Length > 60 ? kind[..60] : kind, FileName = FileStorageService.SafeName(file.FileName),
                FilePath = path, ContentType = type, SizeBytes = file.Length, UploadedById = CurrentUserId
            };
            Db.ClaimDocuments.Add(doc);
            added.Add(doc);
        }
        claim.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Claim.DocumentsUploaded", "Claim", id.ToString(), $"{files.Count} file(s)");
        await Db.SaveChangesAsync();
        return Ok(added.Select(d => d.ToDto()));
    }

    [HttpGet("{id:int}/documents/{docId:int}")]
    public async Task<IActionResult> Document(int id, int docId)
    {
        var c = await GetCustomerAsync();
        var doc = await Db.ClaimDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.ClaimId == id && d.Claim!.CustomerId == c.Id)
            ?? throw new AppException("Document not found.", 404);
        return StoredFile(_files, doc.FilePath, doc.ContentType, doc.FileName);
    }

    [HttpPost("{id:int}/withdraw")]
    public async Task<ActionResult<MessageResponse>> Withdraw(int id)
    {
        var c = await GetCustomerAsync();
        var claim = await Db.Claims.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id) ?? throw new AppException("Claim not found.", 404);
        if (claim.Status is not (ClaimStatus.Submitted or ClaimStatus.UnderReview))
            throw new AppException("Only claims that are still being reviewed can be withdrawn.");
        claim.Status = ClaimStatus.Withdrawn;
        claim.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Claim.Withdrawn", "Claim", id.ToString(), claim.ClaimNumber);
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Your claim has been withdrawn."));
    }
}
