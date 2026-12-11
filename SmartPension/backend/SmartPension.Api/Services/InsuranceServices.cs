using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>
/// Premium rules (all values come from the plan and the system settings):
///   base yearly premium = coverage × plan rate %, never below the plan's minimum yearly premium
///   age loading (age-rated plans only) = (age − start age) × loading % per year
///   discount = quarterly / yearly payment discount (+ loyalty discount on renewals)
///   instalment = yearly premium × months per instalment ÷ 12
/// </summary>
public class PremiumCalculator(SettingsService settings)
{
    public static int MonthsPer(PaymentFrequency f) => f switch
    {
        PaymentFrequency.Monthly => 1,
        PaymentFrequency.Quarterly => 3,
        _ => 12
    };

    public static int AgeOn(DateTime dob, DateTime on)
    {
        var age = on.Year - dob.Year;
        if (dob.Date > on.Date.AddYears(-age)) age--;
        return age;
    }

    public static IReadOnlyList<PaymentFrequency> Frequencies(InsurancePlan plan) =>
        plan.AllowedFrequencies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => Enum.TryParse<PaymentFrequency>(x, true, out var f) ? (PaymentFrequency?)f : null)
            .Where(f => f.HasValue).Select(f => f!.Value).Distinct().ToList();

    public async Task<PremiumQuote> QuoteAsync(InsurancePlan plan, decimal coverage, PaymentFrequency frequency,
        DateTime dateOfBirth, bool renewal = false, bool validate = true)
    {
        var age = AgeOn(dateOfBirth, DateTime.UtcNow);
        if (validate)
        {
            if (!plan.IsActive) throw new AppException("This plan is no longer offered.");
            if (coverage < plan.MinCoverage || coverage > plan.MaxCoverage)
                throw new AppException($"Coverage must be between BDT {plan.MinCoverage:N0} and BDT {plan.MaxCoverage:N0} for this plan.");
            if (age < plan.MinAge || age > plan.MaxAge)
                throw new AppException($"This plan is available for ages {plan.MinAge}–{plan.MaxAge}. Your age is {age}.");
            if (!Frequencies(plan).Contains(frequency))
                throw new AppException($"{frequency} payment is not available for this plan.");
        }

        var baseAnnual = Math.Max(Math.Round(coverage * plan.BaseRatePercent / 100m, 2), plan.MinAnnualPremium);

        decimal ageLoading = 0;
        if (plan.AgeRated)
        {
            var start = await settings.GetIntAsync(SettingKeys.AgeLoadingStartAge, 30);
            var perYear = await settings.GetDecimalAsync(SettingKeys.AgeLoadingPercentPerYear, 2);
            ageLoading = Math.Max(0, age - start) * perYear;
        }

        decimal discount = frequency switch
        {
            PaymentFrequency.Quarterly => await settings.GetDecimalAsync(SettingKeys.QuarterlyDiscountPercent, 2),
            PaymentFrequency.Yearly => await settings.GetDecimalAsync(SettingKeys.YearlyDiscountPercent, 5),
            _ => 0
        };
        if (renewal) discount += await settings.GetDecimalAsync(SettingKeys.RenewalDiscountPercent, 3);
        discount = Math.Min(discount, 50);

        var annual = Math.Round(baseAnnual * (1 + ageLoading / 100m) * (1 - discount / 100m), 2);
        var monthsPer = MonthsPer(frequency);
        var duration = Math.Max(1, plan.DurationMonths);
        var count = Math.Max(1, (int)Math.Ceiling(duration / (double)monthsPer));
        var installment = Math.Round(annual * Math.Min(monthsPer, duration) / 12m, 2);

        return new PremiumQuote(plan.Id, plan.Name, coverage, frequency, age, baseAnnual, ageLoading, discount, annual,
            installment, count, monthsPer, Math.Round(installment * count, 2), duration);
    }
}

/// <summary>Policy life cycle: application, approval, premium schedule, payments, activation, renewal, cancellation and expiry.</summary>
public class PolicyService(AppDbContext db, PremiumCalculator calculator, SettingsService settings,
    NotificationService notify, AuditService audit)
{
    public static readonly ClaimStatus[] OpenClaimStatuses = { ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.Recommended, ClaimStatus.Approved };

    public static decimal LateFeeFor(PremiumPayment p, InsurancePlan plan, DateTime now) =>
        p.Status is PremiumStatus.Pending or PremiumStatus.Overdue && now.Date > p.DueDate.Date
            ? Math.Round(p.Amount * plan.LateFeePercent / 100m, 2) : 0;

    public async Task<Policy> LoadAsync(int policyId) =>
        await db.Policies.Include(p => p.InsurancePlan).ThenInclude(pl => pl!.InsuranceType)
            .Include(p => p.Customer).FirstOrDefaultAsync(p => p.Id == policyId)
        ?? throw new AppException("Policy not found.", 404);

    /// <summary>Creates a Pending application (customer, or an agent on the customer's behalf).</summary>
    public async Task<Policy> ApplyAsync(Customer customer, ApplyPolicyRequest req, string createdByUserId, int? agentId)
    {
        if (customer.Status != AccountStatus.Active)
            throw new AppException("Your customer account is not active. Please contact support.");
        if (await settings.GetBoolAsync(SettingKeys.RequireKycForPolicy, false) && customer.KycStatus != VerificationStatus.Verified)
            throw new AppException("Please complete identity verification before applying for a policy.");

        var plan = await db.InsurancePlans.Include(p => p.InsuranceType).FirstOrDefaultAsync(p => p.Id == req.PlanId)
            ?? throw new AppException("Plan not found.", 404);
        if (plan.InsuranceType is not { IsActive: true }) throw new AppException("This insurance type is not available.");
        if (await db.Policies.AnyAsync(p => p.CustomerId == customer.Id && p.InsurancePlanId == plan.Id && p.Status == PolicyStatus.Pending))
            throw new AppException("You already have an application for this plan waiting for review.");
        if (plan.RequiresNominee && !await db.Nominees.AnyAsync(n => n.CustomerId == customer.Id && !n.IsDeleted))
            throw new AppException("This plan requires at least one nominee. Please add a nominee first.");
        if (!string.IsNullOrWhiteSpace(plan.InsuranceType.InsuredItemLabel) && string.IsNullOrWhiteSpace(req.InsuredItem))
            throw new AppException($"Please enter the {plan.InsuranceType.InsuredItemLabel.ToLowerInvariant()}.");

        var quote = await calculator.QuoteAsync(plan, req.CoverageAmount, req.PaymentFrequency, customer.DateOfBirth);
        var policy = new Policy
        {
            CustomerId = customer.Id, InsurancePlanId = plan.Id, AgentId = agentId ?? customer.AgentId,
            CoverageAmount = quote.CoverageAmount, PaymentFrequency = quote.Frequency, AnnualPremium = quote.AnnualPremium,
            InstallmentAmount = quote.InstallmentAmount, DiscountPercent = quote.DiscountPercent, DurationMonths = quote.DurationMonths,
            InsuredItem = string.IsNullOrWhiteSpace(req.InsuredItem) ? null : req.InsuredItem.Trim(),
            ApplicationNote = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
            Status = PolicyStatus.Pending, CreatedByUserId = createdByUserId
        };
        db.Policies.Add(policy);
        await db.SaveChangesAsync();
        policy.PolicyNumber = $"POL-{plan.InsuranceType.Code}-{DateTime.UtcNow.Year}-{policy.Id:D6}";

        audit.Log("Policy.Applied", nameof(Policy), policy.Id.ToString(), $"{policy.PolicyNumber} {plan.Code} BDT {policy.CoverageAmount:N0}");
        notify.Notify(customer.UserId, "Application received",
            $"Your application {policy.PolicyNumber} for {plan.Name} was received and is waiting for review.",
            "আবেদন গ্রহণ করা হয়েছে", $"{plan.NameBn ?? plan.Name}-এর জন্য আপনার আবেদন {policy.PolicyNumber} গ্রহণ করা হয়েছে এবং পর্যালোচনার অপেক্ষায় আছে।",
            "info", $"/app/policies/{policy.Id}", sendEmail: true);
        await notify.NotifyAdminsAsync("New policy application", $"{customer.FullName} applied for {plan.Name} ({policy.PolicyNumber}).", "/admin/applications");
        await db.SaveChangesAsync();
        return policy;
    }

    public async Task ApproveAsync(Policy policy, DateTime? startDate, string? note, string reviewerId)
    {
        if (policy.Status != PolicyStatus.Pending) throw new AppException("Only pending applications can be approved.");
        var start = (startDate ?? DateTime.UtcNow).Date;
        if (start < DateTime.UtcNow.Date.AddDays(-1)) throw new AppException("The start date cannot be in the past.");
        if (start > DateTime.UtcNow.Date.AddDays(90)) throw new AppException("The start date must be within 90 days.");

        policy.Status = PolicyStatus.Approved;
        policy.StatusReason = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        policy.ReviewedAt = DateTime.UtcNow;
        policy.ReviewedById = reviewerId;
        SetPeriod(policy, start);
        GenerateSchedule(policy);
        policy.UpdatedAt = DateTime.UtcNow;

        var plan = policy.InsurancePlan!;
        notify.Notify(policy.Customer!.UserId, "Policy approved",
            $"{policy.PolicyNumber} ({plan.Name}) is approved. Pay the first premium of BDT {policy.InstallmentAmount:N2} to activate it.",
            "পলিসি অনুমোদিত", $"{policy.PolicyNumber} অনুমোদিত হয়েছে। সক্রিয় করতে প্রথম প্রিমিয়াম BDT {policy.InstallmentAmount:N2} পরিশোধ করুন।",
            "success", "/app/premiums", sendEmail: true);
        audit.Log("Policy.Approved", nameof(Policy), policy.Id.ToString(), $"{policy.PolicyNumber} start {start:yyyy-MM-dd}");
    }

    public void Reject(Policy policy, string reason, string reviewerId)
    {
        if (policy.Status != PolicyStatus.Pending) throw new AppException("Only pending applications can be rejected.");
        policy.Status = PolicyStatus.Rejected;
        policy.StatusReason = reason.Trim();
        policy.ReviewedAt = DateTime.UtcNow;
        policy.ReviewedById = reviewerId;
        policy.UpdatedAt = DateTime.UtcNow;
        notify.Notify(policy.Customer!.UserId, "Policy application rejected",
            $"Your application {policy.PolicyNumber} was not approved. Reason: {reason}",
            "পলিসি আবেদন প্রত্যাখ্যাত", $"আপনার আবেদন {policy.PolicyNumber} অনুমোদিত হয়নি। কারণ: {reason}", "danger",
            $"/app/policies/{policy.Id}", sendEmail: true);
        audit.Log("Policy.Rejected", nameof(Policy), policy.Id.ToString(), reason);
    }

    internal static void SetPeriod(Policy policy, DateTime start)
    {
        policy.StartDate = start;
        policy.EndDate = start.AddMonths(Math.Max(1, policy.DurationMonths)).AddDays(-1);
    }

    internal static void GenerateSchedule(Policy policy)
    {
        var monthsPer = PremiumCalculator.MonthsPer(policy.PaymentFrequency);
        var count = Math.Max(1, (int)Math.Ceiling(Math.Max(1, policy.DurationMonths) / (double)monthsPer));
        for (var i = 0; i < count; i++)
        {
            policy.Premiums.Add(new PremiumPayment
            {
                InstallmentNumber = i + 1,
                DueDate = policy.StartDate!.Value.AddMonths(i * monthsPer),
                Amount = policy.InstallmentAmount,
                InvoiceNumber = $"INV-{policy.Id:D6}-{i + 1:D3}",
                Status = PremiumStatus.Pending
            });
        }
    }

    /// <summary>Records a premium payment (gateway sandbox, or entered by an admin), activates / reinstates the policy and creates the agent commission.</summary>
    public async Task<PremiumPayment> RecordPaymentAsync(int premiumId, PaymentMethod method, string? transactionId,
        string recordedById, string? note, int? customerIdGuard = null)
    {
        var premium = await db.PremiumPayments
            .Include(p => p.Policy).ThenInclude(p => p!.InsurancePlan)
            .Include(p => p.Policy).ThenInclude(p => p!.Customer)
            .FirstOrDefaultAsync(p => p.Id == premiumId) ?? throw new AppException("Premium not found.", 404);
        var policy = premium.Policy!;
        if (customerIdGuard.HasValue && policy.CustomerId != customerIdGuard.Value) throw new AppException("Premium not found.", 404);
        if (premium.Status is not (PremiumStatus.Pending or PremiumStatus.Overdue))
            throw new AppException(premium.Status == PremiumStatus.Paid ? "This premium is already paid." : "This premium cannot be paid.");
        if (policy.Status is not (PolicyStatus.Approved or PolicyStatus.Active or PolicyStatus.Lapsed))
            throw new AppException($"Premiums cannot be paid for a {policy.Status.ToString().ToLowerInvariant()} policy.");
        var earlier = await db.PremiumPayments.AnyAsync(p => p.PolicyId == policy.Id && p.InstallmentNumber < premium.InstallmentNumber
            && (p.Status == PremiumStatus.Pending || p.Status == PremiumStatus.Overdue));
        if (earlier) throw new AppException("Please pay the earlier instalments first.");

        var now = DateTime.UtcNow;
        premium.LateFee = LateFeeFor(premium, policy.InsurancePlan!, now);
        premium.AmountPaid = premium.Amount + premium.LateFee;
        premium.Status = PremiumStatus.Paid;
        premium.PaidAt = now;
        premium.Method = method;
        premium.TransactionId = string.IsNullOrWhiteSpace(transactionId) ? Numbering.Reference("TXN") : transactionId.Trim();
        premium.RecordedById = recordedById;
        premium.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        premium.ReceiptNumber = $"RCPT-{now:yyyyMMdd}-{premium.Id:D6}";
        premium.UpdatedAt = now;

        var customer = policy.Customer!;
        if (policy.Status == PolicyStatus.Approved)
        {
            policy.Status = PolicyStatus.Active;
            policy.ActivatedAt = now;
            notify.Notify(customer.UserId, "Policy activated",
                $"{policy.PolicyNumber} is now active until {policy.EndDate:dd MMM yyyy}. You can download the policy document.",
                "পলিসি সক্রিয়", $"{policy.PolicyNumber} এখন {policy.EndDate:dd MMM yyyy} পর্যন্ত সক্রিয়।", "success",
                $"/app/policies/{policy.Id}", sendEmail: true);
            audit.Log("Policy.Activated", nameof(Policy), policy.Id.ToString(), policy.PolicyNumber);
        }
        else if (policy.Status == PolicyStatus.Lapsed)
        {
            var stillOverdue = await db.PremiumPayments.AnyAsync(p => p.PolicyId == policy.Id && p.Id != premium.Id && p.Status == PremiumStatus.Overdue);
            if (!stillOverdue)
            {
                policy.Status = PolicyStatus.Active;
                policy.StatusReason = null;
                notify.Notify(customer.UserId, "Policy reinstated", $"{policy.PolicyNumber} is active again.",
                    "পলিসি পুনর্বহাল", $"{policy.PolicyNumber} আবার সক্রিয় হয়েছে।", "success", $"/app/policies/{policy.Id}");
                audit.Log("Policy.Reinstated", nameof(Policy), policy.Id.ToString(), policy.PolicyNumber);
            }
        }
        policy.UpdatedAt = now;

        if (policy.AgentId is { } agentId)
        {
            var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == agentId);
            if (agent is { Status: AccountStatus.Active } && agent.CommissionRatePercent > 0)
            {
                db.Commissions.Add(new Commission
                {
                    AgentId = agent.Id, PolicyId = policy.Id, PremiumPayment = premium, PremiumAmount = premium.Amount,
                    RatePercent = agent.CommissionRatePercent,
                    Amount = Math.Round(premium.Amount * agent.CommissionRatePercent / 100m, 2)
                });
                notify.Notify(agent.UserId, "Commission earned",
                    $"BDT {Math.Round(premium.Amount * agent.CommissionRatePercent / 100m, 2):N2} on {policy.PolicyNumber} (instalment {premium.InstallmentNumber}).",
                    null, null, "success", "/agent/commissions");
            }
        }

        notify.Notify(customer.UserId, "Payment received",
            $"BDT {premium.AmountPaid:N2} received for {policy.PolicyNumber}, instalment {premium.InstallmentNumber}. Receipt {premium.ReceiptNumber}.",
            "পেমেন্ট গ্রহণ করা হয়েছে", $"{policy.PolicyNumber}-এর কিস্তি {premium.InstallmentNumber}-এর জন্য BDT {premium.AmountPaid:N2} গ্রহণ করা হয়েছে। রসিদ {premium.ReceiptNumber}।",
            "success", "/app/premiums", sendEmail: true);
        audit.Log("Premium.Paid", nameof(PremiumPayment), premium.Id.ToString(),
            $"{policy.PolicyNumber} #{premium.InstallmentNumber} BDT {premium.AmountPaid:N2} via {method} ({premium.TransactionId})");
        await db.SaveChangesAsync();
        return premium;
    }

    public async Task<Policy> RenewAsync(Policy old, string userId)
    {
        var window = await settings.GetIntAsync(SettingKeys.RenewalWindowDays, 60);
        var today = DateTime.UtcNow.Date;
        if (old.IsRenewed) throw new AppException("This policy has already been renewed.");
        if (old.Status is not (PolicyStatus.Active or PolicyStatus.Expired) || old.EndDate is null)
            throw new AppException("Only active or expired policies can be renewed.");
        if (old.EndDate.Value.Date > today.AddDays(window))
            throw new AppException($"Renewal opens {window} days before the policy ends ({old.EndDate:dd MMM yyyy}).");
        if (old.EndDate.Value.Date < today.AddDays(-window))
            throw new AppException("This policy ended too long ago to renew. Please apply for a new policy.");
        if (await db.PremiumPayments.AnyAsync(p => p.PolicyId == old.Id && p.Status == PremiumStatus.Overdue))
            throw new AppException("Please pay the overdue premiums before renewing.");

        var plan = old.InsurancePlan!;
        var customer = old.Customer!;
        var quote = await calculator.QuoteAsync(plan, old.CoverageAmount, old.PaymentFrequency, customer.DateOfBirth, renewal: true);
        var renewed = new Policy
        {
            CustomerId = old.CustomerId, InsurancePlanId = old.InsurancePlanId, AgentId = old.AgentId,
            CoverageAmount = quote.CoverageAmount, PaymentFrequency = quote.Frequency, AnnualPremium = quote.AnnualPremium,
            InstallmentAmount = quote.InstallmentAmount, DiscountPercent = quote.DiscountPercent, DurationMonths = quote.DurationMonths,
            InsuredItem = old.InsuredItem, Status = PolicyStatus.Approved, RenewedFromPolicyId = old.Id,
            ReviewedAt = DateTime.UtcNow, StatusReason = "Renewal", CreatedByUserId = userId
        };
        db.Policies.Add(renewed);
        await db.SaveChangesAsync();
        renewed.PolicyNumber = $"POL-{plan.InsuranceType!.Code}-{DateTime.UtcNow.Year}-{renewed.Id:D6}";
        var start = old.EndDate.Value.Date.AddDays(1);
        SetPeriod(renewed, start < today ? today : start);
        GenerateSchedule(renewed);
        old.IsRenewed = true;
        old.UpdatedAt = DateTime.UtcNow;

        notify.Notify(customer.UserId, "Policy renewed",
            $"{old.PolicyNumber} was renewed as {renewed.PolicyNumber} with a {quote.DiscountPercent:0.##}% discount. Pay the first premium to activate it.",
            "পলিসি নবায়ন", $"{old.PolicyNumber} নবায়ন করে {renewed.PolicyNumber} করা হয়েছে। সক্রিয় করতে প্রথম প্রিমিয়াম দিন।",
            "success", $"/app/policies/{renewed.Id}", sendEmail: true);
        audit.Log("Policy.Renewed", nameof(Policy), renewed.Id.ToString(), $"{old.PolicyNumber} -> {renewed.PolicyNumber}");
        await db.SaveChangesAsync();
        return renewed;
    }

    public async Task CancelAsync(Policy policy, string reason, bool byCustomer)
    {
        if (policy.Status is not (PolicyStatus.Pending or PolicyStatus.Approved or PolicyStatus.Active or PolicyStatus.Lapsed))
            throw new AppException("This policy cannot be cancelled.");
        if (await db.Claims.AnyAsync(c => c.PolicyId == policy.Id && (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.UnderReview
                || c.Status == ClaimStatus.Recommended || c.Status == ClaimStatus.Approved)))
            throw new AppException("This policy has a claim in progress. It can be cancelled after the claim is closed.");

        var now = DateTime.UtcNow;
        var futures = await db.PremiumPayments
            .Where(p => p.PolicyId == policy.Id && (p.Status == PremiumStatus.Pending || p.Status == PremiumStatus.Overdue)).ToListAsync();
        foreach (var p in futures) { p.Status = PremiumStatus.Cancelled; p.UpdatedAt = now; }
        policy.Status = PolicyStatus.Cancelled;
        policy.StatusReason = reason.Trim();
        policy.CancelledAt = now;
        policy.UpdatedAt = now;

        notify.Notify(policy.Customer!.UserId, "Policy cancelled",
            $"{policy.PolicyNumber} was cancelled{(byCustomer ? " at your request" : "")}. Reason: {reason}. Unpaid instalments were cancelled.",
            "পলিসি বাতিল", $"{policy.PolicyNumber} বাতিল করা হয়েছে। কারণ: {reason}", "warning", $"/app/policies/{policy.Id}", sendEmail: true);
        if (byCustomer)
            await notify.NotifyAdminsAsync("Policy cancelled by customer", $"{policy.PolicyNumber}: {reason}", $"/admin/policies/{policy.Id}");
        audit.Log("Policy.Cancelled", nameof(Policy), policy.Id.ToString(), $"{(byCustomer ? "customer" : "admin")}: {reason}");
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Daily maintenance: marks overdue premiums, lapses / expires policies and sends due and expiry reminders.
    /// Safe to run any number of times.
    /// </summary>
    public async Task<string> RefreshAsync()
    {
        var now = DateTime.UtcNow;
        var today = now.Date;
        int overdue = 0, lapsed = 0, expired = 0, reminders = 0, expiryReminders = 0;

        var late = await db.PremiumPayments.Include(p => p.Policy).ThenInclude(p => p!.InsurancePlan)
            .Where(p => p.Status == PremiumStatus.Pending && p.DueDate < today
                && (p.Policy!.Status == PolicyStatus.Active || p.Policy.Status == PolicyStatus.Lapsed || p.Policy.Status == PolicyStatus.Approved))
            .ToListAsync();
        foreach (var p in late)
        {
            p.Status = PremiumStatus.Overdue;
            p.LateFee = Math.Round(p.Amount * p.Policy!.InsurancePlan!.LateFeePercent / 100m, 2);
            p.UpdatedAt = now;
            overdue++;
        }
        await db.SaveChangesAsync();

        var activeWithOverdue = await db.Policies.Include(p => p.InsurancePlan).Include(p => p.Customer)
            .Where(p => p.Status == PolicyStatus.Active && p.Premiums.Any(x => x.Status == PremiumStatus.Overdue)).ToListAsync();
        foreach (var policy in activeWithOverdue)
        {
            var oldest = await db.PremiumPayments.Where(x => x.PolicyId == policy.Id && x.Status == PremiumStatus.Overdue)
                .OrderBy(x => x.DueDate).Select(x => x.DueDate).FirstAsync();
            if (oldest.AddDays(policy.InsurancePlan!.GracePeriodDays) >= today) continue;
            policy.Status = PolicyStatus.Lapsed;
            policy.StatusReason = $"Premium due {oldest:dd MMM yyyy} not paid within the {policy.InsurancePlan.GracePeriodDays}-day grace period.";
            policy.UpdatedAt = now;
            notify.Notify(policy.Customer!.UserId, "Policy lapsed",
                $"{policy.PolicyNumber} has lapsed because a premium is overdue. Pay the overdue premium to reinstate it.",
                "পলিসি স্থগিত", $"বকেয়া প্রিমিয়ামের কারণে {policy.PolicyNumber} স্থগিত হয়েছে। পুনর্বহালের জন্য বকেয়া পরিশোধ করুন।",
                "danger", "/app/premiums", sendEmail: true);
            audit.Log("Policy.Lapsed", nameof(Policy), policy.Id.ToString(), policy.StatusReason, "system", "system");
            lapsed++;
        }

        var ended = await db.Policies.Include(p => p.Customer)
            .Where(p => (p.Status == PolicyStatus.Active || p.Status == PolicyStatus.Lapsed) && p.EndDate < today).ToListAsync();
        foreach (var policy in ended)
        {
            policy.Status = PolicyStatus.Expired;
            policy.UpdatedAt = now;
            var open = await db.PremiumPayments.Where(x => x.PolicyId == policy.Id && x.Status == PremiumStatus.Pending).ToListAsync();
            foreach (var p in open) { p.Status = PremiumStatus.Cancelled; p.UpdatedAt = now; }
            notify.Notify(policy.Customer!.UserId, "Policy expired", $"{policy.PolicyNumber} ended on {policy.EndDate:dd MMM yyyy}. You can renew it from My policies.",
                "পলিসির মেয়াদ শেষ", $"{policy.PolicyNumber}-এর মেয়াদ {policy.EndDate:dd MMM yyyy} তারিখে শেষ হয়েছে। নবায়ন করতে পারেন।",
                "warning", $"/app/policies/{policy.Id}");
            audit.Log("Policy.Expired", nameof(Policy), policy.Id.ToString(), policy.PolicyNumber, "system", "system");
            expired++;
        }

        var reminderDays = await settings.GetIntAsync(SettingKeys.PremiumReminderDays, 7);
        var dueSoon = await db.PremiumPayments.Include(p => p.Policy).ThenInclude(p => p!.Customer)
            .Where(p => p.Status == PremiumStatus.Pending && p.ReminderSentAt == null && p.DueDate >= today
                && p.DueDate <= today.AddDays(reminderDays)
                && (p.Policy!.Status == PolicyStatus.Active || p.Policy.Status == PolicyStatus.Approved))
            .ToListAsync();
        foreach (var p in dueSoon)
        {
            p.ReminderSentAt = now;
            notify.Notify(p.Policy!.Customer!.UserId, "Premium due soon",
                $"BDT {p.Amount:N2} for {p.Policy.PolicyNumber} (instalment {p.InstallmentNumber}) is due on {p.DueDate:dd MMM yyyy}.",
                "প্রিমিয়াম পরিশোধের সময় আসছে", $"{p.Policy.PolicyNumber}-এর কিস্তি {p.InstallmentNumber}: BDT {p.Amount:N2}, শেষ তারিখ {p.DueDate:dd MMM yyyy}।",
                "warning", "/app/premiums", sendEmail: true);
            reminders++;
        }

        var expiryDays = await settings.GetIntAsync(SettingKeys.ExpiryReminderDays, 30);
        var endingSoon = await db.Policies.Include(p => p.Customer)
            .Where(p => p.Status == PolicyStatus.Active && !p.IsRenewed && p.ExpiryReminderSentAt == null
                && p.EndDate >= today && p.EndDate <= today.AddDays(expiryDays)).ToListAsync();
        foreach (var policy in endingSoon)
        {
            policy.ExpiryReminderSentAt = now;
            notify.Notify(policy.Customer!.UserId, "Policy expiring soon",
                $"{policy.PolicyNumber} ends on {policy.EndDate:dd MMM yyyy}. Renew now to stay covered and get a loyalty discount.",
                "পলিসির মেয়াদ শেষ হচ্ছে", $"{policy.PolicyNumber}-এর মেয়াদ {policy.EndDate:dd MMM yyyy} তারিখে শেষ হবে। নবায়ন করুন।",
                "warning", $"/app/policies/{policy.Id}", sendEmail: true);
            expiryReminders++;
        }

        await db.SaveChangesAsync();
        await notify.FlushEmailsAsync();
        return $"{overdue} premiums overdue, {lapsed} policies lapsed, {expired} expired, {reminders} due reminders, {expiryReminders} expiry reminders";
    }
}

/// <summary>Claim rules: who may claim, how much is payable, decisions and payouts.</summary>
public class ClaimService(AppDbContext db, SettingsService settings, NotificationService notify, AuditService audit)
{
    /// <summary>Coverage still available on a policy: coverage − approved/paid amounts − open requested amounts.</summary>
    public async Task<decimal> RemainingCoverageAsync(Policy policy, int? excludeClaimId = null)
    {
        var claims = await db.Claims.Where(c => c.PolicyId == policy.Id && c.Id != (excludeClaimId ?? 0)).ToListAsync();
        var used = claims.Where(c => c.Status is ClaimStatus.Approved or ClaimStatus.Paid).Sum(c => c.ApprovedAmount ?? 0)
                 + claims.Where(c => c.Status is ClaimStatus.Submitted or ClaimStatus.UnderReview or ClaimStatus.Recommended).Sum(c => c.ClaimAmount);
        return Math.Max(0, policy.CoverageAmount - used);
    }

    /// <summary>Checks every policy condition before a claim is accepted. Throws with a clear message when a rule is broken.</summary>
    public async Task ValidateNewClaimAsync(Customer customer, Policy policy, SubmitClaimRequest req)
    {
        var plan = policy.InsurancePlan!;
        var today = DateTime.UtcNow.Date;
        var incident = req.IncidentDate!.Value.Date;

        if (policy.CustomerId != customer.Id) throw new AppException("Policy not found.", 404);
        if (policy.Status != PolicyStatus.Active)
            throw new AppException($"Claims can only be made on active policies. This policy is {policy.Status.ToString().ToLowerInvariant()}.");
        if (await settings.GetBoolAsync(SettingKeys.RequireKycForClaims, true) && customer.KycStatus != VerificationStatus.Verified)
            throw new AppException("Please complete identity verification before submitting a claim.");
        if (incident > today) throw new AppException("The incident date cannot be in the future.");
        if (incident < policy.StartDate!.Value.Date || incident > policy.EndDate!.Value.Date)
            throw new AppException($"The incident date must be within the policy period ({policy.StartDate:dd MMM yyyy} – {policy.EndDate:dd MMM yyyy}).");
        if (plan.WaitingPeriodDays > 0 && incident < policy.StartDate.Value.Date.AddDays(plan.WaitingPeriodDays))
            throw new AppException($"This plan has a {plan.WaitingPeriodDays}-day waiting period. Claims are accepted for incidents from {policy.StartDate.Value.AddDays(plan.WaitingPeriodDays):dd MMM yyyy}.");
        if (await db.PremiumPayments.AnyAsync(p => p.PolicyId == policy.Id && p.Status == PremiumStatus.Overdue))
            throw new AppException("This policy has an overdue premium. Please pay it before claiming.");

        var categories = (policy.InsurancePlan!.InsuranceType?.ClaimCategories ?? "General")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!categories.Contains(req.Category, StringComparer.OrdinalIgnoreCase))
            throw new AppException($"Choose a claim type: {string.Join(", ", categories)}.");

        var remaining = await RemainingCoverageAsync(policy);
        if (req.ClaimAmount > remaining)
            throw new AppException($"The claim amount is more than the coverage still available (BDT {remaining:N2}).");

        var bank = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == req.BankAccountId && b.CustomerId == customer.Id && !b.IsDeleted)
            ?? throw new AppException("Choose one of your bank accounts for the payout.");
        if (bank.Status != VerificationStatus.Verified)
            throw new AppException("Claim payouts are only made to a verified bank account. Please choose a verified account.");
    }

    /// <summary>Highest amount the insurer can pay: min(claimed, remaining coverage) × claim coverage % − deductible.</summary>
    public async Task<ClaimCalculationDto> CalculateAsync(InsuranceClaim claim)
    {
        var policy = claim.Policy!;
        var plan = policy.InsurancePlan!;
        var remaining = await RemainingCoverageAsync(policy, claim.Id);
        var eligible = Math.Min(claim.ClaimAmount, remaining);
        var covered = Math.Round(eligible * plan.ClaimCoveragePercent / 100m, 2);
        var payable = Math.Max(0, Math.Round(covered - plan.Deductible, 2));
        return new ClaimCalculationDto(claim.ClaimAmount, remaining, eligible, plan.ClaimCoveragePercent, covered, plan.Deductible, payable);
    }

    public async Task DecideAsync(InsuranceClaim claim, bool approve, decimal? amount, string? reason, string actorId, string actorRole)
    {
        if (claim.Status is not (ClaimStatus.Submitted or ClaimStatus.UnderReview or ClaimStatus.Recommended))
            throw new AppException("This claim has already been decided.");
        var now = DateTime.UtcNow;
        var customer = claim.Customer!;

        if (approve)
        {
            var calc = await CalculateAsync(claim);
            var value = Math.Round(amount ?? claim.RecommendedAmount ?? calc.Payable, 2);
            if (value <= 0) throw new AppException("The approved amount must be more than zero.");
            if (value > calc.Payable)
                throw new AppException($"The approved amount cannot be more than the payable amount (BDT {calc.Payable:N2}).");
            var bank = claim.BankAccountId is { } bid ? await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == bid) : null;
            if (bank is null || bank.IsDeleted || bank.Status != VerificationStatus.Verified)
                throw new AppException("The payout bank account is no longer verified. Ask the customer to update it before approving.");

            claim.Status = ClaimStatus.Approved;
            claim.ApprovedAmount = value;
            claim.DecisionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            db.ClaimPayments.Add(new ClaimPayment { Claim = claim, BankAccountId = bank.Id, Amount = value });
            notify.Notify(customer.UserId, "Claim approved",
                $"Claim {claim.ClaimNumber} is approved for BDT {value:N2}. The money will be sent to your bank account ending {Mask.Tail(bank.AccountNumber, 4)}.",
                "দাবি অনুমোদিত", $"দাবি {claim.ClaimNumber} BDT {value:N2} অনুমোদিত হয়েছে। টাকা আপনার ব্যাংক অ্যাকাউন্টে পাঠানো হবে।",
                "success", $"/app/claims/{claim.Id}", sendEmail: true);
            await notify.NotifyAdminsAsync("Claim payout pending", $"{claim.ClaimNumber}: BDT {value:N2} to be paid.", "/admin/claim-payments");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5) throw new AppException("A reason is required to reject a claim.");
            claim.Status = ClaimStatus.Rejected;
            claim.DecisionReason = reason.Trim();
            notify.Notify(customer.UserId, "Claim rejected", $"Claim {claim.ClaimNumber} was not approved. Reason: {reason}",
                "দাবি প্রত্যাখ্যাত", $"দাবি {claim.ClaimNumber} অনুমোদিত হয়নি। কারণ: {reason}", "danger", $"/app/claims/{claim.Id}", sendEmail: true);
        }
        claim.DecidedById = actorId;
        claim.DecidedByRole = actorRole;
        claim.DecidedAt = now;
        claim.UpdatedAt = now;
        audit.Log(approve ? "Claim.Approved" : "Claim.Rejected", "Claim", claim.Id.ToString(),
            approve ? $"{claim.ClaimNumber} BDT {claim.ApprovedAmount:N2} by {actorRole}" : $"{claim.ClaimNumber} by {actorRole}: {reason}");
        await db.SaveChangesAsync();
    }
}

/// <summary>Runs the daily policy maintenance at startup and every 6 hours.</summary>
public class PolicyMaintenanceService(IServiceProvider services, ILogger<PolicyMaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<PolicyService>().RefreshAsync();
                logger.LogInformation("Policy maintenance: {Result}", result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Policy maintenance failed");
            }
            await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
        }
    }
}

/// <summary>Sandbox payment gateway (demo). No money moves. Card 4000 0000 0000 0002 or wallet 01700000000 simulate a decline.</summary>
public class PaymentGatewaySandbox
{
    public (bool Success, string Reference, string? Error) Charge(PaymentMethod method, decimal amount, string? account)
    {
        var digits = new string((account ?? string.Empty).Where(char.IsDigit).ToArray());
        if (amount <= 0) return (false, string.Empty, "Invalid amount.");
        switch (method)
        {
            case PaymentMethod.Card when digits.Length is < 12 or > 19:
                return (false, string.Empty, "Enter a valid card number (sandbox: 4242 4242 4242 4242).");
            case PaymentMethod.Card when digits == "4000000000000002":
                return (false, string.Empty, "The card was declined by the bank (sandbox test card).");
            case PaymentMethod.BKash or PaymentMethod.Nagad or PaymentMethod.Rocket when digits.Length != 11:
                return (false, string.Empty, "Enter the 11-digit wallet number.");
            case PaymentMethod.BKash or PaymentMethod.Nagad or PaymentMethod.Rocket when digits == "01700000000":
                return (false, string.Empty, "Insufficient wallet balance (sandbox test number).");
            case PaymentMethod.Cash:
                return (false, string.Empty, "Cash payments are recorded by the office.");
        }
        return (true, $"SBX-{method.ToString().ToUpperInvariant()}-{DateTime.UtcNow:yyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}", null);
    }
}
