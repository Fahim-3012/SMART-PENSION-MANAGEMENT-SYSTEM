using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>
/// Pension account of a pensioner: monthly pension credits, withdrawals and the running balance.
/// Balance = sum of Credit lines − sum of Debit lines in PensionTransactions. A withdrawal holds money while it is Pending
/// (Available = Balance − pending requests) and is debited when an admin approves it.
/// </summary>
public class PensionAccountService(AppDbContext db, SettingsService settings)
{
    public static string PeriodOf(int year, int month) => $"{year:D4}-{month:D2}";

    public async Task<decimal> BalanceAsync(int customerId)
    {
        var credits = await db.PensionTransactions.Where(t => t.CustomerId == customerId && t.Type == PensionTxnType.Credit)
            .SumAsync(t => (decimal?)t.Amount) ?? 0;
        var debits = await db.PensionTransactions.Where(t => t.CustomerId == customerId && t.Type == PensionTxnType.Debit)
            .SumAsync(t => (decimal?)t.Amount) ?? 0;
        return credits - debits;
    }

    public async Task<decimal> PendingAsync(int customerId) =>
        await db.PensionWithdrawals.Where(w => w.CustomerId == customerId && w.Status == WithdrawalStatus.Pending)
            .SumAsync(w => (decimal?)w.Amount) ?? 0;

    /// <summary>The active registry record the customer signed up with (null when the account is not linked to one).</summary>
    public async Task<PensionRecord?> RecordForAsync(Customer c) =>
        string.IsNullOrEmpty(c.PensionId) ? null
            : await db.PensionRecords.AsNoTracking().FirstOrDefaultAsync(r => r.PensionId == c.PensionId);

    public async Task<(decimal Min, decimal Max)> LimitsAsync() =>
        (await settings.GetDecimalAsync(SettingKeys.MinWithdrawalAmount, 500),
         await settings.GetDecimalAsync(SettingKeys.MaxWithdrawalAmount, 200000));

    public async Task<PensionAccountDto> AccountAsync(Customer c)
    {
        var record = await RecordForAsync(c);
        var balance = await BalanceAsync(c.Id);
        var pending = await PendingAsync(c.Id);
        var credited = await db.PensionTransactions.Where(t => t.CustomerId == c.Id && t.Type == PensionTxnType.Credit)
            .SumAsync(t => (decimal?)t.Amount) ?? 0;
        var withdrawn = await db.PensionTransactions.Where(t => t.CustomerId == c.Id && t.Type == PensionTxnType.Debit)
            .SumAsync(t => (decimal?)t.Amount) ?? 0;
        var lastCredit = await db.PensionTransactions.Where(t => t.CustomerId == c.Id && t.Type == PensionTxnType.Credit)
            .MaxAsync(t => (DateTime?)t.CreatedAt);
        var hasBank = await db.BankAccounts.AnyAsync(b => b.CustomerId == c.Id && !b.IsDeleted && b.Status == VerificationStatus.Verified);
        var (min, max) = await LimitsAsync();
        return new PensionAccountDto(
            record != null, c.PensionId, record?.MonthlyPensionAmount ?? 0,
            balance, pending, Math.Max(0, balance - pending),
            credited, withdrawn, lastCredit,
            min, max,
            c.KycStatus == VerificationStatus.Verified, hasBank, c.Status == AccountStatus.Active);
    }

    /// <summary>
    /// Credits one month of pension to every active customer linked to an active registry record with a monthly amount.
    /// A customer already credited for that month is skipped, so running it twice is safe. The caller saves.
    /// Returns the customers credited (for notifications).
    /// </summary>
    public async Task<(CreditMonthResult Result, List<(string UserId, decimal Amount, decimal Balance)> Credited)> CreditMonthAsync(
        int year, int month, string? byUserId)
    {
        var period = PeriodOf(year, month);
        var label = new DateTime(year, month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

        var linked = await (from c in db.Customers
                            join r in db.PensionRecords on c.PensionId equals r.PensionId
                            where c.PensionId != null && c.Status == AccountStatus.Active && r.IsActive && r.MonthlyPensionAmount > 0
                            select new { c.Id, c.UserId, r.MonthlyPensionAmount }).ToListAsync();

        var done = (await db.PensionTransactions.Where(t => t.Period == period).Select(t => t.CustomerId).ToListAsync()).ToHashSet();

        // Running balances of everyone (a small table: one line per month and withdrawal).
        var sums = await db.PensionTransactions
            .GroupBy(t => new { t.CustomerId, t.Type })
            .Select(g => new { g.Key.CustomerId, g.Key.Type, Total = g.Sum(t => t.Amount) })
            .ToListAsync();
        decimal BalanceOf(int id) =>
            sums.Where(s => s.CustomerId == id && s.Type == PensionTxnType.Credit).Sum(s => s.Total)
            - sums.Where(s => s.CustomerId == id && s.Type == PensionTxnType.Debit).Sum(s => s.Total);

        var credited = new List<(string, decimal, decimal)>();
        var now = DateTime.UtcNow;
        foreach (var x in linked)
        {
            if (done.Contains(x.Id)) continue;
            var after = BalanceOf(x.Id) + x.MonthlyPensionAmount;
            db.PensionTransactions.Add(new PensionTransaction
            {
                CustomerId = x.Id, Type = PensionTxnType.Credit, Amount = x.MonthlyPensionAmount, BalanceAfter = after,
                Description = $"Monthly pension for {label}", Period = period, CreatedAt = now, CreatedById = byUserId
            });
            credited.Add((x.UserId, x.MonthlyPensionAmount, after));
        }

        var skipped = linked.Count(x => done.Contains(x.Id));
        var total = credited.Sum(c => c.Item2);
        var message = credited.Count == 0 && skipped > 0
            ? $"{label} was already credited to all {skipped} linked pensioners."
            : credited.Count == 0
                ? "No linked pensioner to credit yet (pensioners appear here after their first sign-in)."
                : $"{label}: BDT {total:N2} credited to {credited.Count} pensioner(s)." + (skipped > 0 ? $" {skipped} already had it." : "");
        return (new CreditMonthResult(period, credited.Count, skipped, total, message), credited);
    }

    /// <summary>
    /// Makes sure this month's pension is in the pensioner's account (credited the first time the account is opened in a month),
    /// so a pensioner never sees an empty balance just because an admin has not run "Credit monthly pension" yet.
    /// Returns the amount credited (0 when nothing was added). The caller saves.
    /// </summary>
    public async Task<decimal> EnsureCurrentMonthAsync(Customer c)
    {
        if (c.Status != AccountStatus.Active) return 0;
        var record = await RecordForAsync(c);
        if (record is not { IsActive: true } || record.MonthlyPensionAmount <= 0) return 0;
        var now = DateTime.UtcNow;
        var period = PeriodOf(now.Year, now.Month);
        if (await db.PensionTransactions.AnyAsync(t => t.CustomerId == c.Id && t.Period == period)) return 0;
        var label = now.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        db.PensionTransactions.Add(new PensionTransaction
        {
            CustomerId = c.Id, Type = PensionTxnType.Credit, Amount = record.MonthlyPensionAmount,
            BalanceAfter = await BalanceAsync(c.Id) + record.MonthlyPensionAmount,
            Description = $"Monthly pension for {label}", Period = period, CreatedAt = now
        });
        return record.MonthlyPensionAmount;
    }

    public static PensionTransactionDto ToDto(PensionTransaction t) => new(
        t.Id, t.Type, t.Amount, t.BalanceAfter, t.Description, t.Period, t.WithdrawalId, t.Withdrawal?.WithdrawalNumber, t.CreatedAt);

    public static PensionWithdrawalDto ToDto(PensionWithdrawal w) => new(
        w.Id, w.WithdrawalNumber, w.CustomerId, w.Customer?.FullName, w.Customer?.CustomerCode, w.Customer?.PensionId,
        w.Amount, w.Status, w.Note, w.RejectionReason,
        w.BankAccount?.BankName ?? string.Empty, Mask.Tail(w.BankAccount?.AccountNumber),
        w.RequestedAt, w.ReviewedAt, w.PaidAt, w.Reference, w.CancelledAt);
}
