using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartPension.Api.Data;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>Business-rule violation that should be reported to the client.</summary>
public class AppException : Exception
{
    public int StatusCode { get; }
    public AppException(string message, int statusCode = 400) : base(message) => StatusCode = statusCode;
}

/// <summary>Adds audit entries to the current DbContext. Callers persist with SaveChangesAsync.</summary>
public class AuditService(AppDbContext db, IHttpContextAccessor http)
{
    public void Log(string action, string entityType, string? entityId = null, string? details = null,
        string? userId = null, string? userEmail = null)
    {
        var ctx = http.HttpContext;
        var roles = ctx?.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList() ?? new List<string>();
        var role = roles.Contains(Roles.SuperAdmin) ? Roles.SuperAdmin : roles.FirstOrDefault();
        var agent = ctx?.Request.Headers.UserAgent.ToString();
        db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details is { Length: > 1000 } ? details[..1000] : details,
            UserId = userId ?? ctx?.User.FindFirstValue(ClaimTypes.NameIdentifier),
            UserEmail = userEmail ?? ctx?.User.FindFirstValue(ClaimTypes.Email) ?? ctx?.User.FindFirstValue("email"),
            UserRole = role,
            IpAddress = ctx?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = agent is { Length: > 300 } ? agent[..300] : agent,
            CreatedAt = DateTime.UtcNow
        });
    }
}

/// <summary>Adds in-app notifications (bilingual) and, when enabled, sends a copy by email.</summary>
public class NotificationService(AppDbContext db, EmailService email, SettingsService settings, ILogger<NotificationService> logger)
{
    private readonly List<(string UserId, string Title, string Message)> _emailQueue = new();

    public void Notify(string userId, string title, string message, string? titleBn = null, string? messageBn = null,
        string type = "info", string? link = null, bool sendEmail = false)
    {
        db.Notifications.Add(new Notification
        {
            UserId = userId, Title = title, Message = message, TitleBn = titleBn, MessageBn = messageBn,
            Type = type, Link = link, CreatedAt = DateTime.UtcNow
        });
        if (sendEmail) _emailQueue.Add((userId, title, message));
    }

    /// <summary>Notifies every active user in one of the given roles (e.g. all admins).</summary>
    public async Task NotifyRolesAsync(string[] roles, string title, string message, string? link = null, string type = "admin")
    {
        var roleIds = await db.Roles.Where(r => roles.Contains(r.Name!)).Select(r => r.Id).ToListAsync();
        var userIds = await db.UserRoles.Where(ur => roleIds.Contains(ur.RoleId)).Select(ur => ur.UserId).Distinct().ToListAsync();
        var active = await db.Users.Where(u => userIds.Contains(u.Id) && u.IsActive).Select(u => u.Id).ToListAsync();
        foreach (var id in active) Notify(id, title, message, null, null, type, link);
    }

    public Task NotifyAdminsAsync(string title, string message, string? link = null)
        => NotifyRolesAsync(new[] { Roles.Admin, Roles.SuperAdmin }, title, message, link);

    /// <summary>Sends the emails queued with sendEmail:true. Call after SaveChangesAsync; failures are only logged.</summary>
    public async Task FlushEmailsAsync()
    {
        if (_emailQueue.Count == 0) return;
        var items = _emailQueue.ToList();
        _emailQueue.Clear();
        if (!await settings.GetBoolAsync(SettingKeys.EmailNotificationsEnabled, true)) return;
        var ids = items.Select(i => i.UserId).Distinct().ToList();
        var users = await db.Users.Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.Email, u.FullName }).ToListAsync();
        foreach (var (userId, title, message) in items)
        {
            var u = users.FirstOrDefault(x => x.Id == userId);
            if (u?.Email == null) continue;
            try { await email.SendAsync(u.Email, title, $"Dear {u.FullName},\n\n{message}\n\nSmart Pension"); }
            catch (Exception ex) { logger.LogWarning(ex, "Notification email to {UserId} failed", userId); }
        }
    }
}

public class SettingsService(AppDbContext db)
{
    public static readonly Dictionary<string, (string Value, string Description, string Group)> Defaults = new()
    {
        [SettingKeys.RequireEmailVerification] = ("false", "Customers must confirm their email before signing in (true/false)", "Security"),
        [SettingKeys.RequireKycForPolicy] = ("false", "Identity (KYC) must be verified before applying for a policy (true/false)", "Rules"),
        [SettingKeys.RequireKycForClaims] = ("true", "Identity (KYC) must be verified before submitting a claim (true/false)", "Rules"),
        [SettingKeys.FaceMatchThreshold] = ("0.5", "AI face match: maximum face distance accepted (0.3 strict – 0.7 loose)", "Security"),
        [SettingKeys.QuarterlyDiscountPercent] = ("2", "Discount (%) for paying quarterly", "Premium"),
        [SettingKeys.YearlyDiscountPercent] = ("5", "Discount (%) for paying yearly", "Premium"),
        [SettingKeys.RenewalDiscountPercent] = ("3", "Loyalty discount (%) on renewals", "Premium"),
        [SettingKeys.AgeLoadingPercentPerYear] = ("2", "Age-rated plans: premium increase (%) per year above the start age", "Premium"),
        [SettingKeys.AgeLoadingStartAge] = ("30", "Age-rated plans: age from which loading applies", "Premium"),
        [SettingKeys.DefaultAgentCommissionPercent] = ("5", "Default commission (%) for new agents", "Premium"),
        [SettingKeys.PremiumReminderDays] = ("7", "Send premium due reminders this many days before the due date", "Notifications"),
        [SettingKeys.ExpiryReminderDays] = ("30", "Send policy expiry reminders this many days before the end date", "Notifications"),
        [SettingKeys.RenewalWindowDays] = ("60", "Customers can renew this many days before expiry (and after)", "Rules"),
        [SettingKeys.EmailNotificationsEnabled] = ("true", "Send important notifications by email too (true/false)", "Notifications"),
        [SettingKeys.MinWithdrawalAmount] = ("500", "Pension withdrawal: smallest amount (BDT) per request", "Pension"),
        [SettingKeys.MaxWithdrawalAmount] = ("200000", "Pension withdrawal: largest amount (BDT) per request", "Pension"),
        [SettingKeys.SupportPhone] = ("16xxx", "Customer care phone (leave empty to hide)", "Support"),
        [SettingKeys.SupportEmail] = ("support@smartpension.local", "Customer care email (leave empty to hide)", "Support"),
        [SettingKeys.SupportHours] = ("Sun–Thu, 9:00 AM – 5:00 PM", "Customer care hours", "Support"),
    };

    public static readonly Dictionary<string, (decimal Min, decimal Max)> NumericRanges = new()
    {
        [SettingKeys.FaceMatchThreshold] = (0.3m, 0.7m),
        [SettingKeys.MinWithdrawalAmount] = (0, 100000),
        [SettingKeys.MaxWithdrawalAmount] = (100, 10000000),
        [SettingKeys.QuarterlyDiscountPercent] = (0, 20),
        [SettingKeys.YearlyDiscountPercent] = (0, 30),
        [SettingKeys.RenewalDiscountPercent] = (0, 30),
        [SettingKeys.AgeLoadingPercentPerYear] = (0, 10),
        [SettingKeys.AgeLoadingStartAge] = (18, 70),
        [SettingKeys.DefaultAgentCommissionPercent] = (0, 40),
        [SettingKeys.PremiumReminderDays] = (1, 60),
        [SettingKeys.ExpiryReminderDays] = (1, 120),
        [SettingKeys.RenewalWindowDays] = (1, 180),
    };

    public static readonly HashSet<string> BooleanKeys = new()
    {
        SettingKeys.RequireEmailVerification, SettingKeys.RequireKycForPolicy, SettingKeys.RequireKycForClaims,
        SettingKeys.EmailNotificationsEnabled
    };

    public async Task<string> GetAsync(string key)
    {
        var s = await db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key);
        return s?.Value ?? (Defaults.TryGetValue(key, out var d) ? d.Value : string.Empty);
    }

    public async Task<decimal> GetDecimalAsync(string key, decimal fallback) =>
        decimal.TryParse(await GetAsync(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public async Task<int> GetIntAsync(string key, int fallback) =>
        int.TryParse(await GetAsync(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public async Task<bool> GetBoolAsync(string key, bool fallback) =>
        bool.TryParse(await GetAsync(key), out var v) ? v : fallback;
}

/// <summary>Validates and stores uploaded images and PDF documents outside the web root.</summary>
public class FileStorageService(IWebHostEnvironment env)
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private static readonly Dictionary<string, string> Images = new()
    {
        ["image/jpeg"] = ".jpg", ["image/png"] = ".png", ["image/webp"] = ".webp"
    };
    private static readonly Dictionary<string, string> Documents = new(Images) { ["application/pdf"] = ".pdf" };

    private string Root => Path.Combine(env.ContentRootPath, "App_Data", "uploads");

    public Task<(string RelativePath, string ContentType)> SaveImageAsync(IFormFile file, string folder)
        => SaveAsync(file, folder, Images, "Only JPG, PNG or WEBP images are allowed.");

    /// <summary>Images or PDF (NID copies, medical reports, police reports, invoices…).</summary>
    public Task<(string RelativePath, string ContentType)> SaveDocumentAsync(IFormFile file, string folder)
        => SaveAsync(file, folder, Documents, "Only PDF, JPG, PNG or WEBP files are allowed.");

    private async Task<(string RelativePath, string ContentType)> SaveAsync(IFormFile file, string folder,
        Dictionary<string, string> allowed, string typeError)
    {
        if (file is null || file.Length == 0) throw new AppException("Please attach a file.");
        if (file.Length > MaxBytes) throw new AppException("Each file must be smaller than 5 MB.");
        if (!allowed.TryGetValue(file.ContentType.ToLowerInvariant(), out var ext)) throw new AppException(typeError);

        // Verify the file signature (magic bytes) rather than trusting the client's content type.
        var header = new byte[12];
        await using (var s = file.OpenReadStream())
        {
            var read = await s.ReadAsync(header.AsMemory(0, header.Length));
            if (read < 4 || !SignatureMatches(header, ext)) throw new AppException("The uploaded file is damaged or not the type it claims to be.");
        }

        var safeFolder = string.Concat(folder.Where(char.IsLetterOrDigit));
        var dir = Path.Combine(Root, safeFolder);
        Directory.CreateDirectory(dir);
        var name = $"{Guid.NewGuid():N}{ext}";
        await using (var target = File.Create(Path.Combine(dir, name)))
        await using (var source = file.OpenReadStream())
            await source.CopyToAsync(target);

        return (Path.Combine(safeFolder, name), file.ContentType.ToLowerInvariant());
    }

    public Stream? OpenRead(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;
        var full = Path.GetFullPath(Path.Combine(Root, relativePath));
        if (!full.StartsWith(Path.GetFullPath(Root), StringComparison.Ordinal) || !File.Exists(full)) return null;
        return File.OpenRead(full);
    }

    /// <summary>File name safe for display and Content-Disposition headers.</summary>
    public static string SafeName(string? name)
    {
        var n = Path.GetFileName(name ?? "file");
        n = string.Concat(n.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' '));
        return string.IsNullOrWhiteSpace(n) ? "file" : (n.Length > 120 ? n[^120..] : n);
    }

    private static bool SignatureMatches(byte[] h, string ext) => ext switch
    {
        ".jpg" => h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".png" => h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
        ".webp" => h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46 && h[8] == 0x57 && h[9] == 0x45 && h[10] == 0x42 && h[11] == 0x50,
        ".pdf" => h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46, // %PDF
        _ => false
    };
}

public class EmailSettings
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string From { get; set; } = "no-reply@smartpension.local";
    public string FromName { get; set; } = "Smart Pension";
    /// <summary>Base URL of the frontend, used in verification and password-reset links.</summary>
    public string FrontendUrl { get; set; } = "http://localhost:5173";
}

/// <summary>
/// Sends email through SMTP when Email:Host is configured. Without SMTP (development), each message is written to
/// App_Data/outbox as a .txt file and to the log, so verification and password-reset links can still be tested.
/// </summary>
public class EmailService(IOptions<EmailSettings> options, IWebHostEnvironment env, ILogger<EmailService> logger)
{
    public EmailSettings Settings => options.Value;
    public bool SmtpConfigured => !string.IsNullOrWhiteSpace(options.Value.Host);

    public async Task SendAsync(string to, string subject, string body)
    {
        var s = options.Value;
        if (!SmtpConfigured)
        {
            var dir = Path.Combine(env.ContentRootPath, "App_Data", "outbox");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(file, $"To: {to}\nSubject: {subject}\nDate: {DateTime.UtcNow:u}\n\n{body}\n");
            logger.LogInformation("[DEV EMAIL] To {To}: {Subject} (saved to {File})\n{Body}", to, subject, file, body);
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(s.From, s.FromName), Subject = subject, Body = body, IsBodyHtml = false
        };
        message.To.Add(to);
        using var client = new SmtpClient(s.Host, s.Port) { EnableSsl = s.EnableSsl };
        if (!string.IsNullOrWhiteSpace(s.User)) client.Credentials = new NetworkCredential(s.User, s.Password);
        await client.SendMailAsync(message);
    }
}

/// <summary>Human-readable reference numbers (CUS-2026-000012, POL-LIFE-2026-000031, INV-…).</summary>
public static class Numbering
{
    public static string Code(string prefix, int id, DateTime? at = null) => $"{prefix}-{(at ?? DateTime.UtcNow).Year}-{id:D6}";
    public static string Reference(string prefix) => $"{prefix}-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
}
