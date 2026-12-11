using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>Pensioner registry (master list): CSV import with validation, and record → DTO.</summary>
public class RegistryService(AppDbContext db, AuditService audit, NotificationService notify)
{
    public const int MaxRows = 20000;
    public static readonly string[] RequiredColumns =
        { "PensionId", "FullName", "NidNumber", "DateOfBirth", "Gender", "PensionType", "FormerOrganization", "Designation", "RetirementDate", "MonthlyPensionAmount" };
    public static readonly string[] OptionalColumns = { "FullNameBn", "EmployeeId", "LastBasicSalary", "Phone" };

    private static readonly Regex PensionIdRx = new(@"^[A-Z0-9-]{4,30}$", RegexOptions.Compiled);
    private static readonly Regex NidRx = new(@"^(\d{10}|\d{13}|\d{17})$", RegexOptions.Compiled);
    private static readonly Regex PhoneRx = new(@"^(\+?880)?01[3-9]\d{8}$", RegexOptions.Compiled);
    private static readonly string[] DateFormats = { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy/MM/dd", "M/d/yyyy" };

    public static string NormalizeId(string? id) => (id ?? string.Empty).Trim().ToUpperInvariant();

    public static PensionRecordDto ToDto(PensionRecord r, string? customerCode = null) => new(
        r.Id, r.PensionId, r.FullName, r.FullNameBn, r.NidNumber, r.DateOfBirth, r.Gender, r.PensionType, r.FormerOrganization,
        r.Designation, r.EmployeeId, r.RetirementDate, r.LastBasicSalary, r.MonthlyPensionAmount, r.Phone, r.IsActive,
        r.ClaimedByCustomerId, customerCode, r.ClaimedAt, r.ImportBatch, r.UpdatedAt);

    /// <summary>Validates one row and fills <paramref name="target"/>. Returns the first error or null.</summary>
    public static string? Apply(IReadOnlyDictionary<string, string> v, PensionRecord target)
    {
        string Get(string k) => v.TryGetValue(k, out var x) ? x.Trim() : string.Empty;

        var id = NormalizeId(Get("PensionId"));
        if (!PensionIdRx.IsMatch(id)) return "PensionId must be 4–30 letters, digits or hyphens.";
        var name = Get("FullName");
        if (name.Length is < 3 or > 150) return "FullName must be 3–150 characters.";
        var nid = Get("NidNumber");
        if (!NidRx.IsMatch(nid)) return "NidNumber must be 10, 13 or 17 digits.";
        if (!TryDate(Get("DateOfBirth"), out var dob)) return "DateOfBirth is not a valid date (use YYYY-MM-DD).";
        if (!TryDate(Get("RetirementDate"), out var ret)) return "RetirementDate is not a valid date (use YYYY-MM-DD).";
        var today = DateTime.UtcNow.Date;
        if (dob > today.AddYears(-18)) return "DateOfBirth is not valid for a pensioner.";
        if (ret > today.AddYears(1)) return "RetirementDate is too far in the future.";
        if (ret < dob.AddYears(18)) return "RetirementDate must be at least 18 years after DateOfBirth.";
        if (nid.Length == 17 && nid[..4] != dob.Year.ToString(CultureInfo.InvariantCulture))
            return "A 17-digit NID must start with the birth year.";
        if (!TryGender(Get("Gender"), out var gender)) return "Gender must be Male, Female or Other.";
        if (!Enum.TryParse<PensionType>(Get("PensionType").Replace(" ", ""), true, out var type) || !Enum.IsDefined(type))
            return "PensionType must be one of: " + string.Join(", ", Enum.GetNames<PensionType>()) + ".";
        var org = Get("FormerOrganization");
        if (org.Length is < 2 or > 150) return "FormerOrganization is required.";
        var des = Get("Designation");
        if (des.Length is < 2 or > 100) return "Designation is required.";
        if (!TryMoney(Get("MonthlyPensionAmount"), out var monthly) || monthly <= 0 || monthly > 10_000_000)
            return "MonthlyPensionAmount must be a number greater than 0.";
        decimal basic = 0;
        var basicRaw = Get("LastBasicSalary");
        if (basicRaw.Length > 0 && (!TryMoney(basicRaw, out basic) || basic < 0)) return "LastBasicSalary must be a number.";
        var phone = Get("Phone");
        if (phone.Length > 0 && !PhoneRx.IsMatch(phone)) return "Phone must be a Bangladeshi mobile number.";
        var bn = Get("FullNameBn");
        var emp = Get("EmployeeId");

        target.PensionId = id;
        target.FullName = name;
        target.FullNameBn = bn.Length == 0 ? null : bn[..Math.Min(bn.Length, 150)];
        target.NidNumber = nid;
        target.DateOfBirth = dob;
        target.Gender = gender;
        target.PensionType = type;
        target.FormerOrganization = org;
        target.Designation = des;
        target.EmployeeId = emp.Length == 0 ? null : emp[..Math.Min(emp.Length, 50)];
        target.RetirementDate = ret;
        target.MonthlyPensionAmount = Math.Round(monthly, 2);
        target.LastBasicSalary = Math.Round(basic, 2);
        target.Phone = phone.Length == 0 ? null : phone;
        target.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    private static bool TryDate(string s, out DateTime d) =>
        DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

    private static bool TryMoney(string s, out decimal m) =>
        decimal.TryParse(s.Replace(",", "").Replace("৳", "").Replace("BDT", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out m);

    private static bool TryGender(string s, out Gender g)
    {
        switch (s.Trim().ToLowerInvariant())
        {
            case "m": case "male": case "পুরুষ": g = Gender.Male; return true;
            case "f": case "female": case "নারী": case "মহিলা": g = Gender.Female; return true;
            case "o": case "other": case "অন্যান্য": g = Gender.Other; return true;
            default: g = Gender.Other; return false;
        }
    }

    public async Task<ImportResult> ImportAsync(Stream csv, bool dryRun, string fileName)
    {
        var rows = ParseCsv(csv);
        if (rows.Count == 0) throw new AppException("The file is empty.");
        var header = rows[0].Select(h => h.Trim().TrimStart('﻿')).ToList();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++) if (header[i].Length > 0) index.TryAdd(header[i], i);
        var missing = RequiredColumns.Where(c => !index.ContainsKey(c)).ToList();
        if (missing.Count > 0) throw new AppException("Missing column(s): " + string.Join(", ", missing) + ". Download the template to see the expected header.");
        if (rows.Count - 1 > MaxRows) throw new AppException($"A file can contain at most {MaxRows:N0} records.");

        var existing = await db.PensionRecords.ToListAsync();
        var byId = existing.ToDictionary(r => r.PensionId);
        var nidOwner = existing.ToDictionary(r => r.NidNumber, r => r.PensionId);
        var seenIds = new HashSet<string>();
        var seenNids = new HashSet<string>();
        var errors = new List<ImportError>();
        int created = 0, updated = 0, unchanged = 0, failed = 0, dataRows = 0;
        var batch = $"{DateTime.UtcNow:yyyyMMddHHmmss}";
        var amountChanges = new List<(int CustomerId, decimal Amount)>();

        for (var line = 1; line < rows.Count; line++)
        {
            var cells = rows[line];
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            dataRows++;
            var values = index.ToDictionary(kv => kv.Key, kv => kv.Value < cells.Count ? cells[kv.Value] : string.Empty, StringComparer.OrdinalIgnoreCase);
            var rawId = NormalizeId(values.GetValueOrDefault("PensionId"));
            void Fail(string m) { failed++; if (errors.Count < 500) errors.Add(new ImportError(line + 1, rawId, m)); }

            var candidate = new PensionRecord();
            var err = Apply(values, candidate);
            if (err != null) { Fail(err); continue; }
            if (!seenIds.Add(candidate.PensionId)) { Fail("PensionId appears more than once in this file."); continue; }
            if (!seenNids.Add(candidate.NidNumber)) { Fail("NidNumber appears more than once in this file."); continue; }
            if (nidOwner.TryGetValue(candidate.NidNumber, out var owner) && owner != candidate.PensionId)
            { Fail($"NidNumber already belongs to record {owner}."); continue; }

            if (byId.TryGetValue(candidate.PensionId, out var current))
            {
                var claimed = current.ClaimedByCustomerId != null;
                if (claimed && (current.NidNumber != candidate.NidNumber || current.DateOfBirth != candidate.DateOfBirth || current.FullName != candidate.FullName))
                { Fail("This record already has an account; name, NID and date of birth cannot be changed by import."); continue; }
                if (SameData(current, candidate)) { unchanged++; continue; }
                if (current.ClaimedByCustomerId is int cid && current.MonthlyPensionAmount != candidate.MonthlyPensionAmount)
                    amountChanges.Add((cid, candidate.MonthlyPensionAmount));
                if (!dryRun) CopyEditable(candidate, current, claimed);
                updated++;
            }
            else
            {
                candidate.ImportBatch = batch;
                if (!dryRun) db.PensionRecords.Add(candidate);
                nidOwner[candidate.NidNumber] = candidate.PensionId;
                created++;
            }
        }

        if (!dryRun && (created + updated) > 0)
        {
            foreach (var (cid, amount) in amountChanges)
            {
                var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == cid);
                if (c == null) continue;
                c.MonthlyIncome = amount;
                c.UpdatedAt = DateTime.UtcNow;
                notify.Notify(c.UserId, "Monthly pension updated", $"Your monthly pension in the registry is now BDT {amount:N2}.",
                    "মাসিক পেনশন হালনাগাদ", $"রেজিস্ট্রিতে আপনার মাসিক পেনশন এখন ৳{amount:N2}।", "info", "/app/profile");
            }
            audit.Log("Registry.Imported", nameof(PensionRecord), batch, $"{fileName}: {created} created, {updated} updated, {unchanged} unchanged, {failed} with errors");
            await db.SaveChangesAsync();
        }
        return new ImportResult(dryRun, dataRows, created, updated, unchanged, failed, errors);
    }

    private static bool SameData(PensionRecord a, PensionRecord b) =>
        a.FullName == b.FullName && a.FullNameBn == b.FullNameBn && a.NidNumber == b.NidNumber && a.DateOfBirth == b.DateOfBirth
        && a.Gender == b.Gender && a.PensionType == b.PensionType && a.FormerOrganization == b.FormerOrganization
        && a.Designation == b.Designation && a.EmployeeId == b.EmployeeId && a.RetirementDate == b.RetirementDate
        && a.MonthlyPensionAmount == b.MonthlyPensionAmount && a.LastBasicSalary == b.LastBasicSalary && a.Phone == b.Phone;

    /// <summary>Copies fields; for a record that already has an account the identity fields are kept.</summary>
    public static void CopyEditable(PensionRecord from, PensionRecord to, bool claimed)
    {
        if (!claimed)
        {
            to.FullName = from.FullName;
            to.NidNumber = from.NidNumber;
            to.DateOfBirth = from.DateOfBirth;
        }
        to.FullNameBn = from.FullNameBn;
        to.Gender = from.Gender;
        to.PensionType = from.PensionType;
        to.FormerOrganization = from.FormerOrganization;
        to.Designation = from.Designation;
        to.EmployeeId = from.EmployeeId;
        to.RetirementDate = from.RetirementDate;
        to.MonthlyPensionAmount = from.MonthlyPensionAmount;
        to.LastBasicSalary = from.LastBasicSalary;
        to.Phone = from.Phone;
        to.UpdatedAt = DateTime.UtcNow;
    }

    public static string TemplateCsv() => string.Join(",", RequiredColumns.Concat(OptionalColumns)) + "\r\n";

    /// <summary>RFC 4180-style parser: quoted fields, escaped quotes, commas and line breaks inside quotes.</summary>
    public static List<List<string>> ParseCsv(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
                continue;
            }
            switch (c)
            {
                case '"': inQuotes = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n': row.Add(field.ToString()); field.Clear(); rows.Add(row); row = new List<string>(); break;
                default: field.Append(c); break;
            }
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}

/// <summary>
/// Customer sign-in for pensioners: Pension ID + NID + date of birth are checked against the registry,
/// then a 6-digit one-time code is sent to the registry phone. The first successful sign-in opens the customer account from the
/// registry record with identity (KYC) already verified; later sign-ins reuse the same account.
/// </summary>
public class PensionLoginService(AppDbContext db, IMemoryCache cache, IConfiguration config, IWebHostEnvironment env,
    ILogger<PensionLoginService> logger, UserManager<ApplicationUser> users, AuditService audit, NotificationService notify)
{
    public const int ValidMinutes = 5;
    private const int MaxAttempts = 5;
    private const string NoMatch =
        "We could not find a pensioner record with these details. Check your Pension ID, NID number and date of birth.";

    private sealed class PendingOtp
    {
        public int RecordId { get; init; }
        public byte[] Hash { get; init; } = Array.Empty<byte>();
        public DateTime ExpiresAt { get; init; }
        public int Attempts { get; set; }
    }

    private static byte[] HashCode(string requestId, string code) => SHA256.HashData(Encoding.UTF8.GetBytes(requestId + ":" + code));

    public static string MaskPhone(string? phone) =>
        string.IsNullOrEmpty(phone) || phone.Length < 7 ? string.Empty : phone[..3] + new string('•', phone.Length - 6) + phone[^3..];

    public async Task<PensionOtpChallenge> StartAsync(PensionLoginStartRequest req)
    {
        var id = RegistryService.NormalizeId(req.PensionId);
        var nid = req.NidNumber.Trim();
        var dob = req.DateOfBirth!.Value.Date;
        var r = await db.PensionRecords.FirstOrDefaultAsync(x => x.PensionId == id);
        if (r == null || !r.IsActive || r.NidNumber != nid || r.DateOfBirth.Date != dob)
        {
            audit.Log("Auth.PensionLoginFailed", nameof(PensionRecord), r?.Id.ToString(), id);
            await db.SaveChangesAsync();
            throw new AppException(NoMatch, StatusCodes.Status400BadRequest);
        }

        var showOnScreen = config.GetValue("Otp:ShowCodeOnScreen", true);
        if (string.IsNullOrWhiteSpace(r.Phone) && !showOnScreen)
            throw new AppException("No mobile number is recorded for this pension. Please contact the pension office to add it.");

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var requestId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var expires = DateTime.UtcNow.AddMinutes(ValidMinutes);
        cache.Set("pension-otp:" + requestId, new PendingOtp { RecordId = r.Id, Hash = HashCode(requestId, code), ExpiresAt = expires },
            TimeSpan.FromMinutes(ValidMinutes));

        await SendSmsAsync(r.Phone, $"Smart Pension: your sign-in code is {code}. It is valid for {ValidMinutes} minutes. Never share it.");
        audit.Log("Auth.OtpSent", nameof(PensionRecord), r.Id.ToString(), $"{r.PensionId} → {MaskPhone(r.Phone)}");
        await db.SaveChangesAsync();

        return new PensionOtpChallenge(requestId, string.IsNullOrEmpty(r.Phone) ? null : MaskPhone(r.Phone), expires, ValidMinutes,
            r.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? r.FullName, showOnScreen ? code : null);
    }

    /// <summary>Checks the code; returns the signed-in user (creating the customer account on the first sign-in).</summary>
    public async Task<ApplicationUser> VerifyAsync(PensionLoginVerifyRequest req)
    {
        var key = "pension-otp:" + req.RequestId;
        if (!cache.TryGetValue(key, out PendingOtp? pending) || pending == null || pending.ExpiresAt < DateTime.UtcNow)
            throw new AppException("This code has expired. Please request a new code.", StatusCodes.Status400BadRequest);
        if (!CryptographicOperations.FixedTimeEquals(HashCode(req.RequestId, req.Code.Trim()), pending.Hash))
        {
            pending.Attempts++;
            if (pending.Attempts >= MaxAttempts)
            {
                cache.Remove(key);
                throw new AppException("Too many wrong codes. Please start again.", StatusCodes.Status400BadRequest);
            }
            throw new AppException($"The code is not correct. {MaxAttempts - pending.Attempts} attempt(s) left.", StatusCodes.Status400BadRequest);
        }
        cache.Remove(key);

        var record = await db.PensionRecords.FirstOrDefaultAsync(x => x.Id == pending.RecordId)
            ?? throw new AppException(NoMatch, StatusCodes.Status400BadRequest);
        if (!record.IsActive) throw new AppException(NoMatch, StatusCodes.Status400BadRequest);
        var now = DateTime.UtcNow;

        Customer? customer = null;
        if (record.ClaimedByCustomerId is int cid) customer = await db.Customers.FirstOrDefaultAsync(x => x.Id == cid);
        customer ??= await db.Customers.FirstOrDefaultAsync(x => x.NidNumber == record.NidNumber);

        ApplicationUser user;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (customer != null)
        {
            user = await users.FindByIdAsync(customer.UserId) ?? throw new AppException("Account not found.", StatusCodes.Status404NotFound);
            customer.PensionId ??= record.PensionId;
            if (customer.KycStatus != VerificationStatus.Verified) MarkVerified(customer, record, now);
            customer.UpdatedAt = now;
        }
        else
        {
            var email = $"{record.PensionId.ToLowerInvariant()}@pensioner.smartpension.local";
            var existing = await users.FindByEmailAsync(email);
            if (existing != null) user = existing;
            else
            {
                // No password: pensioners sign in with Pension ID + NID + date of birth + OTP (they may add a password later).
                user = new ApplicationUser
                {
                    UserName = email, Email = email, EmailConfirmed = true, FullName = record.FullName, PhoneNumber = record.Phone,
                    PreferredLanguage = "bn", CreatedAt = now
                };
                var created = await users.CreateAsync(user);
                if (!created.Succeeded) throw new AppException(string.Join(" ", created.Errors.Select(e => e.Description)));
            }
            if (!await users.IsInRoleAsync(user, Roles.Customer)) await users.AddToRoleAsync(user, Roles.Customer);

            customer = new Customer
            {
                UserId = user.Id, FullName = record.FullName, FullNameBn = record.FullNameBn, NidNumber = record.NidNumber,
                DateOfBirth = record.DateOfBirth, Gender = record.Gender, Phone = record.Phone ?? string.Empty, Address = string.Empty,
                Occupation = OccupationOf(record), MonthlyIncome = record.MonthlyPensionAmount, Status = AccountStatus.Active,
                PensionId = record.PensionId, CreatedAt = now, UpdatedAt = now
            };
            MarkVerified(customer, record, now);
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            customer.CustomerCode = Numbering.Code("CUS", customer.Id);
            notify.Notify(user.Id, "Welcome to Smart Pension",
                $"Your account was opened from pension record {record.PensionId}. Customer number: {customer.CustomerCode}. Your identity is already verified.",
                "স্মার্ট পেনশনে স্বাগতম",
                $"পেনশন রেকর্ড {record.PensionId} থেকে আপনার অ্যাকাউন্ট খোলা হয়েছে। গ্রাহক নম্বর: {customer.CustomerCode}। আপনার পরিচয় যাচাই সম্পন্ন।",
                "success", "/app/profile");
            audit.Log("Customer.Registered", nameof(Customer), customer.Id.ToString(), $"{customer.CustomerCode} from pensioner registry {record.PensionId}", user.Id, user.Email);
        }

        if (record.ClaimedByCustomerId == null) { record.ClaimedByCustomerId = customer.Id; record.ClaimedAt = now; }
        if (!user.IsActive || customer.Status is AccountStatus.Suspended or AccountStatus.Deactivated)
            throw new AppException("This account is suspended or deactivated. Please contact customer care.", StatusCodes.Status403Forbidden);
        if (await users.IsLockedOutAsync(user))
            throw new AppException("This account is locked. Please try again later or contact customer care.", StatusCodes.Status423Locked);

        user.LastLoginAt = now;
        await users.UpdateAsync(user);
        audit.Log("Auth.Login", "User", user.Id, "customer (Pension ID + OTP)", user.Id, user.Email);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return user;
    }

    private static void MarkVerified(Customer c, PensionRecord r, DateTime now)
    {
        c.KycStatus = VerificationStatus.Verified;
        c.KycNote = $"Verified automatically: Pension ID, NID, date of birth and mobile OTP match registry record {r.PensionId}.";
        c.KycSubmittedAt ??= now;
        c.KycReviewedAt = now;
    }

    private static string OccupationOf(PensionRecord r)
    {
        var text = r.PensionType == PensionType.OldAge ? r.Designation : $"Retired {r.Designation}, {r.FormerOrganization}";
        return text.Length > 100 ? text[..100] : text;
    }

    /// <summary>No SMS gateway in the demo: the message is logged and saved to App_Data/outbox (like emails).</summary>
    private async Task SendSmsAsync(string? phone, string text)
    {
        logger.LogInformation("SMS to {Phone}: {Text}", string.IsNullOrEmpty(phone) ? "(no phone)" : MaskPhone(phone), text);
        try
        {
            var dir = Path.Combine(env.ContentRootPath, "App_Data", "outbox");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"sms-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..40] + ".txt"),
                $"To: {phone ?? "(no phone in registry)"}\nDate: {DateTime.UtcNow:u}\n\n{text}\n");
        }
        catch (Exception ex) { logger.LogWarning(ex, "Could not write SMS to the outbox."); }
    }
}
