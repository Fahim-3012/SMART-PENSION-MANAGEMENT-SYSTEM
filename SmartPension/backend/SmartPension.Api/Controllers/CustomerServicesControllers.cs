using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

[Route("api/customer/bank-accounts")]
[Authorize(Policy = Policies.CustomerOnly)]
public class BankAccountsController : CustomerControllerBase
{
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public BankAccountsController(AppDbContext db, AuditService audit, NotificationService notify) : base(db)
    {
        _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<BankAccountDto>>> List()
    {
        var c = await GetCustomerAsync();
        var list = await Db.BankAccounts.Where(b => b.CustomerId == c.Id && !b.IsDeleted)
            .OrderByDescending(b => b.IsPrimary).ThenByDescending(b => b.CreatedAt).ToListAsync();
        return Ok(list.Select(b => b.ToDto()));
    }

    [HttpGet("{id:int}/history")]
    public async Task<ActionResult<IEnumerable<BankVerificationDto>>> History(int id)
    {
        var c = await GetCustomerAsync();
        if (!await Db.BankAccounts.AnyAsync(b => b.Id == id && b.CustomerId == c.Id)) throw new AppException("Bank account not found.", 404);
        var list = await Db.BankVerifications.Where(v => v.BankAccountId == id).OrderByDescending(v => v.CreatedAt).ToListAsync();
        return Ok(list.Select(v => v.ToDto()));
    }

    [HttpPost]
    public async Task<ActionResult<BankAccountDto>> Create(BankAccountInput req)
    {
        var c = await GetCustomerAsync();
        var count = await Db.BankAccounts.CountAsync(b => b.CustomerId == c.Id && !b.IsDeleted);
        if (count >= 3) throw new AppException("You can register up to 3 bank accounts.");
        if (await Db.BankAccounts.AnyAsync(b => b.CustomerId == c.Id && !b.IsDeleted && b.AccountNumber == req.AccountNumber))
            throw new AppException("This account number is already added.");
        if (!NamesMatch(req.AccountHolderName, c.FullName))
            return ValidationField(nameof(req.AccountHolderName), "The account holder name must match your name on the profile.");

        var account = new BankAccount
        {
            CustomerId = c.Id, BankName = req.BankName.Trim(), BranchName = req.BranchName.Trim(),
            AccountHolderName = req.AccountHolderName.Trim(), AccountNumber = req.AccountNumber, RoutingNumber = req.RoutingNumber,
            IsPrimary = count == 0
        };
        account.Verifications.Add(new BankVerification { Action = "Submitted", StatusAfter = VerificationStatus.Pending, ActorId = CurrentUserId, ActorName = c.FullName });
        Db.BankAccounts.Add(account);
        await Db.SaveChangesAsync();
        _audit.Log("BankAccount.Added", nameof(BankAccount), account.Id.ToString(), $"{account.BankName} {Mask.Tail(account.AccountNumber)}");
        await _notify.NotifyAdminsAsync("Bank verification needed", $"{c.FullName} ({c.CustomerCode}) added a bank account.", "/admin/bank-verifications");
        await Db.SaveChangesAsync();
        return Ok(account.ToDto());
    }

    /// <summary>Changing the details sends the account back for verification.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<BankAccountDto>> Update(int id, BankAccountInput req)
    {
        var c = await GetCustomerAsync();
        var account = await Db.BankAccounts.FirstOrDefaultAsync(b => b.Id == id && b.CustomerId == c.Id && !b.IsDeleted)
            ?? throw new AppException("Bank account not found.", 404);
        if (await Db.ClaimPayments.AnyAsync(p => p.BankAccountId == id && p.Status == ClaimPaymentStatus.Pending))
            throw new AppException("A claim payout to this account is in progress. Please wait until it is paid.");
        if (!NamesMatch(req.AccountHolderName, c.FullName))
            return ValidationField(nameof(req.AccountHolderName), "The account holder name must match your name on the profile.");
        if (await Db.BankAccounts.AnyAsync(b => b.CustomerId == c.Id && b.Id != id && !b.IsDeleted && b.AccountNumber == req.AccountNumber))
            throw new AppException("This account number is already added.");

        account.BankName = req.BankName.Trim();
        account.BranchName = req.BranchName.Trim();
        account.AccountHolderName = req.AccountHolderName.Trim();
        account.AccountNumber = req.AccountNumber;
        account.RoutingNumber = req.RoutingNumber;
        account.Status = VerificationStatus.Pending;
        account.RejectionReason = null;
        account.VerifiedAt = null;
        account.UpdatedAt = DateTime.UtcNow;
        Db.BankVerifications.Add(new BankVerification
        {
            BankAccountId = id, Action = "Updated", StatusAfter = VerificationStatus.Pending, ActorId = CurrentUserId, ActorName = c.FullName,
            Note = "Details changed by the customer"
        });
        _audit.Log("BankAccount.Updated", nameof(BankAccount), id.ToString(), $"{account.BankName} {Mask.Tail(account.AccountNumber)}");
        await _notify.NotifyAdminsAsync("Bank verification needed", $"{c.FullName} changed a bank account.", "/admin/bank-verifications");
        await Db.SaveChangesAsync();
        return Ok(account.ToDto());
    }

    [HttpPut("{id:int}/primary")]
    public async Task<ActionResult<MessageResponse>> SetPrimary(int id)
    {
        var c = await GetCustomerAsync();
        var accounts = await Db.BankAccounts.Where(b => b.CustomerId == c.Id && !b.IsDeleted).ToListAsync();
        var target = accounts.FirstOrDefault(b => b.Id == id) ?? throw new AppException("Bank account not found.", 404);
        if (target.Status == VerificationStatus.Rejected) throw new AppException("A rejected account cannot be primary.");
        foreach (var a in accounts) a.IsPrimary = a.Id == id;
        _audit.Log("BankAccount.PrimaryChanged", nameof(BankAccount), id.ToString());
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Primary account updated."));
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<MessageResponse>> Delete(int id)
    {
        var c = await GetCustomerAsync();
        var account = await Db.BankAccounts.FirstOrDefaultAsync(b => b.Id == id && b.CustomerId == c.Id && !b.IsDeleted)
            ?? throw new AppException("Bank account not found.", 404);
        if (await Db.Claims.AnyAsync(x => x.BankAccountId == id && (x.Status == ClaimStatus.Submitted || x.Status == ClaimStatus.UnderReview
                || x.Status == ClaimStatus.Recommended || x.Status == ClaimStatus.Approved)))
            throw new AppException("This account is linked to a claim in progress and cannot be removed.");
        account.IsDeleted = true;
        account.IsPrimary = false;
        account.UpdatedAt = DateTime.UtcNow;
        Db.BankVerifications.Add(new BankVerification { BankAccountId = id, Action = "Removed", StatusAfter = account.Status, ActorId = CurrentUserId, ActorName = c.FullName });
        var next = await Db.BankAccounts.Where(b => b.CustomerId == c.Id && b.Id != id && !b.IsDeleted)
            .OrderByDescending(b => b.Status == VerificationStatus.Verified).FirstOrDefaultAsync();
        if (next != null && !await Db.BankAccounts.AnyAsync(b => b.CustomerId == c.Id && b.Id != id && !b.IsDeleted && b.IsPrimary)) next.IsPrimary = true;
        _audit.Log("BankAccount.Removed", nameof(BankAccount), id.ToString());
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Bank account removed."));
    }

    private static bool NamesMatch(string a, string b) =>
        string.Equals(string.Join(' ', a.Split(' ', StringSplitOptions.RemoveEmptyEntries)),
            string.Join(' ', b.Split(' ', StringSplitOptions.RemoveEmptyEntries)), StringComparison.OrdinalIgnoreCase);
}

[Route("api/customer/nominees")]
[Authorize(Policy = Policies.CustomerOnly)]
public class NomineesController : CustomerControllerBase
{
    private readonly AuditService _audit;
    private readonly FileStorageService _files;
    private readonly NotificationService _notify;

    public NomineesController(AppDbContext db, AuditService audit, FileStorageService files, NotificationService notify) : base(db)
    {
        _audit = audit; _files = files; _notify = notify;
    }

    /// <summary>Current nominees; includeHistory=true also returns removed ones.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<NomineeDto>>> List([FromQuery] bool includeHistory = false)
    {
        var c = await GetCustomerAsync();
        var q = Db.Nominees.Where(n => n.CustomerId == c.Id);
        if (!includeHistory) q = q.Where(n => !n.IsDeleted);
        var list = await q.OrderBy(n => n.IsDeleted).ThenBy(n => n.CreatedAt).ToListAsync();
        return Ok(list.Select(n => n.ToDto()));
    }

    [HttpPost]
    public async Task<ActionResult<NomineeDto>> Create(NomineeRequest req)
    {
        var c = await GetCustomerAsync();
        if (await Db.Nominees.CountAsync(n => n.CustomerId == c.Id && !n.IsDeleted) >= 5) throw new AppException("You can add up to 5 nominees.");
        await EnsureShareAsync(c.Id, req.SharePercentage, null);
        if (req.NidNumber != null && req.NidNumber == c.NidNumber) throw new AppException("You cannot be your own nominee.");
        var n = new Nominee { CustomerId = c.Id };
        Apply(n, req);
        Db.Nominees.Add(n);
        await Db.SaveChangesAsync();
        _audit.Log("Nominee.Added", nameof(Nominee), n.Id.ToString(), $"{n.FullName} ({n.Relationship}) {n.SharePercentage:0.##}%");
        await _notify.NotifyAdminsAsync("Nominee review needed", $"{c.FullName} added nominee {n.FullName}.", "/admin/nominees");
        await Db.SaveChangesAsync();
        return Ok(n.ToDto());
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<NomineeDto>> Update(int id, NomineeRequest req)
    {
        var c = await GetCustomerAsync();
        var n = await Db.Nominees.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id && !x.IsDeleted)
            ?? throw new AppException("Nominee not found.", 404);
        await EnsureShareAsync(c.Id, req.SharePercentage, id);
        var before = $"{n.FullName}, {n.Relationship}, {n.SharePercentage:0.##}%";
        var existingNid = n.NidNumber;
        Apply(n, req);
        // The client only sees a masked NID, so an empty value on update means "keep the current NID".
        if (string.IsNullOrWhiteSpace(req.NidNumber)) n.NidNumber = existingNid;
        n.Status = VerificationStatus.Pending;
        n.ReviewNote = null;
        n.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Nominee.Updated", nameof(Nominee), n.Id.ToString(), $"{before} -> {n.FullName}, {n.Relationship}, {n.SharePercentage:0.##}%");
        await Db.SaveChangesAsync();
        return Ok(n.ToDto());
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<MessageResponse>> Delete(int id)
    {
        var c = await GetCustomerAsync();
        var n = await Db.Nominees.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id && !x.IsDeleted)
            ?? throw new AppException("Nominee not found.", 404);
        n.IsDeleted = true;
        n.DeletedAt = DateTime.UtcNow;
        n.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Nominee.Removed", nameof(Nominee), id.ToString(), n.FullName);
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Nominee removed. It stays in your nominee history."));
    }

    [HttpPost("{id:int}/document")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<NomineeDto>> UploadDocument(int id, IFormFile file)
    {
        var c = await GetCustomerAsync();
        var n = await Db.Nominees.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id && !x.IsDeleted)
            ?? throw new AppException("Nominee not found.", 404);
        var (path, type) = await _files.SaveDocumentAsync(file, "nominee");
        n.DocumentPath = path;
        n.DocumentContentType = type;
        n.DocumentName = FileStorageService.SafeName(file.FileName);
        n.Status = VerificationStatus.Pending;
        n.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Nominee.DocumentUploaded", nameof(Nominee), id.ToString(), n.DocumentName);
        await Db.SaveChangesAsync();
        return Ok(n.ToDto());
    }

    [HttpGet("{id:int}/document")]
    public async Task<IActionResult> Document(int id)
    {
        var c = await GetCustomerAsync();
        var n = await Db.Nominees.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id) ?? throw new AppException("Nominee not found.", 404);
        return StoredFile(_files, n.DocumentPath, n.DocumentContentType ?? "application/octet-stream", n.DocumentName);
    }

    private static void Apply(Nominee n, NomineeRequest r)
    {
        n.FullName = r.FullName.Trim();
        n.Relationship = r.Relationship.Trim();
        n.NidNumber = string.IsNullOrWhiteSpace(r.NidNumber) ? null : r.NidNumber;
        n.Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone;
        n.DateOfBirth = r.DateOfBirth?.Date;
        n.SharePercentage = Math.Round(r.SharePercentage, 2);
    }

    private async Task EnsureShareAsync(int customerId, decimal share, int? excludeId)
    {
        var others = await Db.Nominees.Where(n => n.CustomerId == customerId && !n.IsDeleted && n.Id != (excludeId ?? 0))
            .SumAsync(n => (decimal?)n.SharePercentage) ?? 0;
        if (others + share > 100)
            throw new AppException($"Total nominee share cannot exceed 100%. Remaining share: {100 - others:0.##}%.");
    }
}

/// <summary>Identity (KYC): NID document upload and AI face verification (demo).</summary>
[Route("api/customer/identity")]
[Authorize(Policy = Policies.CustomerOnly)]
public class IdentityController : CustomerControllerBase
{
    private readonly FileStorageService _files;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;
    private readonly SettingsService _settings;

    public IdentityController(AppDbContext db, FileStorageService files, AuditService audit, NotificationService notify,
        SettingsService settings) : base(db)
    {
        _files = files; _audit = audit; _notify = notify; _settings = settings;
    }

    [HttpGet]
    public async Task<ActionResult<IdentityStatusDto>> Status()
    {
        var c = await GetCustomerAsync();
        var history = await Db.FaceVerifications.Where(f => f.CustomerId == c.Id).OrderByDescending(f => f.SubmittedAt).Take(20).ToListAsync();
        var threshold = (double)await _settings.GetDecimalAsync(SettingKeys.FaceMatchThreshold, 0.5m);
        return Ok(new IdentityStatusDto(c.KycStatus, c.KycNote, c.KycSubmittedAt, c.KycReviewedAt, c.NidFrontPath != null,
            c.NidBackPath != null, c.FaceDescriptor != null, c.FaceEnrolledAt, threshold, history.Select(h => h.ToDto()).ToList()));
    }

    /// <summary>Uploads NID front (required) and back (optional) photos or PDF and sends the identity for admin review.</summary>
    [HttpPost("documents")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<MessageResponse>> Documents(IFormFile? nidFront, IFormFile? nidBack)
    {
        var c = await GetCustomerAsync();
        if (c.KycStatus == VerificationStatus.Verified) throw new AppException("Your identity is already verified.");
        if (nidFront == null && c.NidFrontPath == null) throw new AppException("Please upload the front side of your NID.");
        if (nidFront != null)
        {
            var (path, type) = await _files.SaveDocumentAsync(nidFront, "kyc");
            c.NidFrontPath = path; c.NidFrontContentType = type;
        }
        if (nidBack != null)
        {
            var (path, type) = await _files.SaveDocumentAsync(nidBack, "kyc");
            c.NidBackPath = path; c.NidBackContentType = type;
        }
        c.KycStatus = VerificationStatus.Pending;
        c.KycNote = null;
        c.KycSubmittedAt = DateTime.UtcNow;
        c.UpdatedAt = DateTime.UtcNow;
        _audit.Log("Kyc.Submitted", nameof(Customer), c.Id.ToString());
        await _notify.NotifyAdminsAsync("Identity verification needed", $"{c.FullName} ({c.CustomerCode}) submitted NID documents.", "/admin/identity");
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Your documents were submitted. An administrator will review them soon."));
    }

    [HttpGet("nid/{side}")]
    public async Task<IActionResult> Nid(string side)
    {
        var c = await GetCustomerAsync();
        return side == "back"
            ? StoredFile(_files, c.NidBackPath, c.NidBackContentType ?? "image/jpeg", "nid-back")
            : StoredFile(_files, c.NidFrontPath, c.NidFrontContentType ?? "image/jpeg", "nid-front");
    }

    /// <summary>
    /// AI face verification (demo). The browser runs face-api.js: face detection, landmarks, a blink / head-turn liveness
    /// challenge and a 128-number descriptor. The SERVER compares it with the enrolled face (Euclidean distance) and decides.
    /// The first successful capture enrols the face. Production systems need server-side liveness and an official reference photo.
    /// </summary>
    [HttpPost("face")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<FaceResultDto>> Face([FromForm] IFormFile photo, [FromForm] FaceVerifyForm form)
    {
        var c = await GetCustomerAsync();
        double[] live;
        try { live = JsonSerializer.Deserialize<double[]>(form.Descriptor) ?? Array.Empty<double>(); }
        catch (JsonException) { throw new AppException("The face data could not be read. Please try again."); }
        if (live.Length != 128 || live.Any(v => double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 1.5))
            throw new AppException("The face data is not valid. Please try again.");

        var (path, contentType) = await _files.SaveImageAsync(photo, "face");
        var now = DateTime.UtcNow;
        var threshold = (double)await _settings.GetDecimalAsync(SettingKeys.FaceMatchThreshold, 0.5m);
        var fv = new FaceVerification
        {
            CustomerId = c.Id, PhotoPath = path, PhotoContentType = contentType, SubmittedAt = now, ReviewedAt = now,
            LivenessPassed = form.LivenessPassed, LivenessChallenge = form.Challenge
        };
        string outcome, message;
        double? distance = null;

        if (c.FaceDescriptor == null)
        {
            if (!form.LivenessPassed) throw new AppException("The liveness challenge was not completed. Please try again.");
            c.FaceDescriptor = JsonSerializer.Serialize(live);
            c.FaceEnrolledAt = now;
            c.FacePhotoPath = path;
            fv.Purpose = FaceCheckPurpose.Enrollment;
            fv.Method = "AI-Enrollment";
            fv.Status = VerificationStatus.Verified;
            outcome = "Enrolled";
            message = "Your face is enrolled. An administrator will compare it with your NID photo.";
        }
        else
        {
            var reference = JsonSerializer.Deserialize<double[]>(c.FaceDescriptor) ?? Array.Empty<double>();
            if (reference.Length != 128) throw new AppException("Your enrolled face data is damaged. Ask customer care to reset it.", 409);
            distance = Math.Round(Math.Sqrt(reference.Zip(live, (a, b) => (a - b) * (a - b)).Sum()), 4);
            fv.MatchDistance = distance;
            fv.Purpose = FaceCheckPurpose.Verification;
            if (form.LivenessPassed && distance <= threshold)
            {
                fv.Method = "AI";
                fv.Status = VerificationStatus.Verified;
                outcome = "Verified";
                message = "Face matched your enrolled face.";
            }
            else
            {
                fv.Method = "AI-Failed";
                fv.Status = VerificationStatus.Rejected;
                fv.RejectionReason = !form.LivenessPassed ? "AI: the liveness challenge was not completed."
                    : $"AI: face did not match the enrolled face (distance {distance:0.000}, limit {threshold:0.00}).";
                outcome = form.LivenessPassed ? "NotMatched" : "LivenessFailed";
                message = form.LivenessPassed ? "The face did not match your enrolled face. Try again in good light." : "The liveness challenge was not completed. Please try again.";
            }
        }

        c.UpdatedAt = now;
        Db.FaceVerifications.Add(fv);
        await Db.SaveChangesAsync();
        _audit.Log($"Face.{fv.Method}", nameof(FaceVerification), fv.Id.ToString(),
            distance is null ? "face enrolled" : $"distance {distance:0.000} / limit {threshold:0.00}, liveness {(form.LivenessPassed ? "passed" : "failed")}");
        if (fv.Purpose == FaceCheckPurpose.Enrollment && c.KycStatus != VerificationStatus.Verified)
            await _notify.NotifyAdminsAsync("Face enrolled", $"{c.FullName} ({c.CustomerCode}) enrolled a face for identity review.", "/admin/identity");
        await Db.SaveChangesAsync();
        return Ok(new FaceResultDto(outcome, distance, threshold, message, fv.ToDto()));
    }

    [HttpGet("face/{id:int}/photo")]
    public async Task<IActionResult> FacePhoto(int id)
    {
        var c = await GetCustomerAsync();
        var fv = await Db.FaceVerifications.FirstOrDefaultAsync(f => f.Id == id && f.CustomerId == c.Id) ?? throw new AppException("Not found.", 404);
        return StoredFile(_files, fv.PhotoPath, fv.PhotoContentType, "face.jpg");
    }
}

[Route("api/customer/statements")]
[Authorize(Policy = Policies.CustomerOnly)]
public class StatementsController : CustomerControllerBase
{
    private readonly DetailBuilder _details;
    private readonly PdfService _pdf;
    private readonly AuditService _audit;

    public StatementsController(AppDbContext db, DetailBuilder details, PdfService pdf, AuditService audit) : base(db)
    {
        _details = details; _pdf = pdf; _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<StatementDto>> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await _details.StatementAsync(await GetCustomerAsync(), from, to));

    [HttpGet("pdf")]
    public async Task<IActionResult> Pdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var c = await GetCustomerAsync();
        var s = await _details.StatementAsync(c, from, to);
        _audit.Log("Statement.Downloaded", nameof(Customer), c.Id.ToString(), $"{s.From:yyyy-MM-dd} to {s.To:yyyy-MM-dd}");
        await Db.SaveChangesAsync();
        return File(_pdf.Statement(s), "application/pdf", $"statement-{s.From:yyyyMMdd}-{s.To:yyyyMMdd}.pdf");
    }
}

[Route("api/customer/complaints")]
[Authorize(Policy = Policies.CustomerOnly)]
public class ComplaintsController : CustomerControllerBase
{
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public ComplaintsController(AppDbContext db, AuditService audit, NotificationService notify) : base(db)
    {
        _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ComplaintDto>>> List()
    {
        var c = await GetCustomerAsync();
        var list = await Db.Complaints.Where(x => x.CustomerId == c.Id).OrderByDescending(x => x.CreatedAt).ToListAsync();
        return Ok(list.Select(x => x.ToDto()));
    }

    [HttpPost]
    public async Task<ActionResult<ComplaintDto>> Create(ComplaintRequest req)
    {
        var c = await GetCustomerAsync();
        if (await Db.Complaints.CountAsync(x => x.CustomerId == c.Id && x.CreatedAt > DateTime.UtcNow.AddDays(-1)) >= 5)
            throw new AppException("You can submit up to 5 complaints a day. Please wait for our response.");
        var complaint = new Complaint { CustomerId = c.Id, Category = req.Category.Trim(), Subject = req.Subject.Trim(), Message = req.Message.Trim() };
        Db.Complaints.Add(complaint);
        await Db.SaveChangesAsync();
        complaint.ComplaintNumber = Numbering.Code("CMP", complaint.Id);
        _audit.Log("Complaint.Created", nameof(Complaint), complaint.Id.ToString(), $"{complaint.ComplaintNumber} {complaint.Subject}");
        _notify.Notify(c.UserId, "Complaint received", $"Your complaint {complaint.ComplaintNumber} was received. We will respond soon.",
            "অভিযোগ গ্রহণ করা হয়েছে", $"আপনার অভিযোগ {complaint.ComplaintNumber} গ্রহণ করা হয়েছে। শীঘ্রই উত্তর দেওয়া হবে।", "info", "/app/support");
        await _notify.NotifyAdminsAsync("New complaint", $"{c.FullName}: {complaint.Subject}", "/admin/complaints");
        await Db.SaveChangesAsync();
        return Ok(complaint.ToDto());
    }
}

/// <summary>The assistant answers everyone about insurance and every feature of their own portal; customers also get their own data, staff their work queue.</summary>
[Route("api/assistant")]
[AllowAnonymous]
public class AssistantController : ApiControllerBase
{
    private readonly AssistantService _assistant;
    private readonly IConfiguration _config;
    public AssistantController(AssistantService assistant, IConfiguration config) { _assistant = assistant; _config = config; }

    [HttpPost("chat")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("assistant")]
    public async Task<ActionResult<AssistantReply>> Chat(AssistantRequest req)
    {
        var signedIn = User.Identity?.IsAuthenticated == true;
        var role = !signedIn ? AppGuide.Visitor
            : User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.Admin) ? Roles.Admin
            : User.IsInRole(Roles.ClaimOfficer) ? Roles.ClaimOfficer
            : User.IsInRole(Roles.Agent) ? Roles.Agent
            : User.IsInRole(Roles.Customer) ? Roles.Customer : AppGuide.Visitor;
        // Assistant:Language = "detect" (default: answer in the language of the question; Banglish → Bangla),
        // "bn" (always Bangla), "en" (always English) or "auto" (follow the app's language switch).
        var setting = (_config["Assistant:Language"] ?? "detect").Trim().ToLowerInvariant();
        var lang = setting switch
        {
            "bn" => "bn",
            "en" => "en",
            "auto" => req.Language,
            _ => AssistantService.DetectLanguage(req.Message, req.Language)
        };
        return Ok(await _assistant.ReplyAsync(signedIn ? CurrentUserId : null, role, req.Message, lang));
    }
}

[Route("api/notifications")]
[Authorize]
public class NotificationsController : ApiControllerBase
{
    private readonly AppDbContext _db;
    public NotificationsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationDto>>> List([FromQuery] PageQuery q, [FromQuery] bool unreadOnly = false)
    {
        var query = _db.Notifications.Where(n => n.UserId == CurrentUserId);
        if (unreadOnly) query = query.Where(n => !n.IsRead);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(n => n.Title.Contains(s) || n.Message.Contains(s));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(n => n.CreatedAt).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<NotificationDto>(items.Select(n => n.ToDto()).ToList(), total, q.Page, q.PageSize));
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<object>> UnreadCount()
        => Ok(new { count = await _db.Notifications.CountAsync(n => n.UserId == CurrentUserId && !n.IsRead) });

    [HttpPost("{id:int}/read")]
    public async Task<ActionResult<MessageResponse>> MarkRead(int id)
    {
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == CurrentUserId)
            ?? throw new AppException("Notification not found.", 404);
        n.IsRead = true;
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Marked as read."));
    }

    [HttpPost("read-all")]
    public async Task<ActionResult<MessageResponse>> MarkAllRead()
    {
        await _db.Notifications.Where(n => n.UserId == CurrentUserId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        return Ok(new MessageResponse("All notifications marked as read."));
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<MessageResponse>> Delete(int id)
    {
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == CurrentUserId)
            ?? throw new AppException("Notification not found.", 404);
        _db.Notifications.Remove(n);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Notification deleted."));
    }
}
