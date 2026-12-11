using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

/// <summary>
/// The signed-in pensioner's pension account: balance, ledger (history of credits and withdrawals) and withdrawal requests.
/// </summary>
[Route("api/customer/pension")]
[Authorize(Policy = Policies.CustomerOnly)]
public class CustomerPensionController : CustomerControllerBase
{
    private readonly PensionAccountService _pension;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public CustomerPensionController(AppDbContext db, PensionAccountService pension, AuditService audit, NotificationService notify) : base(db)
    {
        _pension = pension; _audit = audit; _notify = notify;
    }

    [HttpGet]
    public async Task<ActionResult<PensionAccountDto>> Account()
    {
        var c = await GetCustomerAsync();
        var credited = await _pension.EnsureCurrentMonthAsync(c);
        if (credited > 0)
        {
            _notify.Notify(c.UserId, "Monthly pension credited", $"BDT {credited:N2} pension for this month was added to your pension balance.",
                "মাসিক পেনশন জমা হয়েছে", $"এ মাসের পেনশন BDT {credited:N2} আপনার পেনশন ব্যালেন্সে জমা হয়েছে।", "success", "/app/pension");
            try { await Db.SaveChangesAsync(); }
            catch (DbUpdateException) { Db.ChangeTracker.Clear(); } // another request credited it at the same moment
        }
        return Ok(await _pension.AccountAsync(c));
    }

    /// <summary>Ledger lines, newest first. Status = "Credit" or "Debit" filters by type.</summary>
    [HttpGet("transactions")]
    public async Task<ActionResult<PagedResult<PensionTransactionDto>>> Transactions([FromQuery] PageQuery q)
    {
        var c = await GetCustomerAsync();
        var query = Db.PensionTransactions.AsNoTracking().Include(t => t.Withdrawal).Where(t => t.CustomerId == c.Id);
        var type = ParseEnum<PensionTxnType>(q.Status);
        if (type != null) query = query.Where(t => t.Type == type);
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<PensionTransactionDto>(items.Select(x => PensionAccountService.ToDto(x)).ToList(), total, q.Page, q.PageSize));
    }

    /// <summary>Every withdrawal the customer asked for (all states), newest first: the withdrawal history.</summary>
    [HttpGet("withdrawals")]
    public async Task<ActionResult<PagedResult<PensionWithdrawalDto>>> Withdrawals([FromQuery] PageQuery q)
    {
        var c = await GetCustomerAsync();
        var query = Db.PensionWithdrawals.AsNoTracking().Include(w => w.Customer).Include(w => w.BankAccount).Where(w => w.CustomerId == c.Id);
        var status = ParseEnum<WithdrawalStatus>(q.Status);
        if (status != null) query = query.Where(w => w.Status == status);
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(w => w.RequestedAt).ThenByDescending(w => w.Id).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<PensionWithdrawalDto>(items.Select(x => PensionAccountService.ToDto(x)).ToList(), total, q.Page, q.PageSize));
    }

    [HttpPost("withdrawals")]
    public async Task<ActionResult<PensionWithdrawalDto>> CreateWithdrawal(WithdrawalRequest req)
    {
        var c = await GetCustomerAsync();
        if (c.Status != AccountStatus.Active) throw new AppException("Your account is not active, so you cannot withdraw money.", 403);
        if (await _pension.RecordForAsync(c) == null)
            throw new AppException("This account is not linked to a pension record, so it has no pension balance.");
        if (c.KycStatus != VerificationStatus.Verified)
            throw new AppException("Please verify your identity first (Identity verification page).");

        var amount = Math.Round(req.Amount, 2);
        var (min, max) = await _pension.LimitsAsync();
        if (amount < min) return ValidationField(nameof(req.Amount), $"The smallest withdrawal is BDT {min:N2}.");
        if (amount > max) return ValidationField(nameof(req.Amount), $"The largest withdrawal per request is BDT {max:N2}.");

        var balance = await _pension.BalanceAsync(c.Id);
        var available = balance - await _pension.PendingAsync(c.Id);
        if (amount > available)
            return ValidationField(nameof(req.Amount), $"You can withdraw up to BDT {Math.Max(0, available):N2} now.");

        var bank = await Db.BankAccounts.FirstOrDefaultAsync(b => b.Id == req.BankAccountId && b.CustomerId == c.Id && !b.IsDeleted);
        if (bank == null) return ValidationField(nameof(req.BankAccountId), "Choose one of your bank accounts.");
        if (bank.Status != VerificationStatus.Verified)
            return ValidationField(nameof(req.BankAccountId), "This bank account is not verified yet. Choose a verified account.");

        var w = new PensionWithdrawal
        {
            CustomerId = c.Id, BankAccountId = bank.Id, Amount = amount,
            Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(), RequestedAt = DateTime.UtcNow
        };
        Db.PensionWithdrawals.Add(w);
        await Db.SaveChangesAsync();
        w.WithdrawalNumber = Numbering.Code("WDL", w.Id);
        _audit.Log("Withdrawal.Requested", nameof(PensionWithdrawal), w.Id.ToString(), $"{w.WithdrawalNumber} BDT {amount:N2} to {Mask.Tail(bank.AccountNumber)}");
        _notify.Notify(c.UserId, "Withdrawal request received",
            $"Your request {w.WithdrawalNumber} for BDT {amount:N2} is waiting for approval.",
            "টাকা তোলার অনুরোধ গ্রহণ করা হয়েছে", $"আপনার অনুরোধ {w.WithdrawalNumber} (BDT {amount:N2}) অনুমোদনের অপেক্ষায় আছে।",
            "info", "/app/pension");
        await _notify.NotifyAdminsAsync("New pension withdrawal", $"{c.FullName} asked to withdraw BDT {amount:N2} ({w.WithdrawalNumber}).", "/admin/withdrawals");
        await Db.SaveChangesAsync();

        w.Customer = c;
        w.BankAccount = bank;
        return Ok(PensionAccountService.ToDto(w));
    }

    [HttpPost("withdrawals/{id:int}/cancel")]
    public async Task<ActionResult<MessageResponse>> Cancel(int id)
    {
        var c = await GetCustomerAsync();
        var w = await Db.PensionWithdrawals.FirstOrDefaultAsync(x => x.Id == id && x.CustomerId == c.Id)
            ?? throw new AppException("Withdrawal not found.", 404);
        if (w.Status != WithdrawalStatus.Pending) throw new AppException("Only a request that is still waiting for approval can be cancelled.");
        w.Status = WithdrawalStatus.Cancelled;
        w.CancelledAt = DateTime.UtcNow;
        _audit.Log("Withdrawal.Cancelled", nameof(PensionWithdrawal), id.ToString(), w.WithdrawalNumber);
        await Db.SaveChangesAsync();
        return Ok(new MessageResponse("Your withdrawal request was cancelled."));
    }
}

/// <summary>Admin side: approve, reject and pay withdrawals; credit the monthly pension.</summary>
[Route("api/admin/pension")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminPensionController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly PensionAccountService _pension;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;

    public AdminPensionController(AppDbContext db, PensionAccountService pension, AuditService audit, NotificationService notify)
    {
        _db = db; _pension = pension; _audit = audit; _notify = notify;
    }

    [HttpGet("stats")]
    public async Task<ActionResult<PensionAdminStatsDto>> Stats()
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var pending = _db.PensionWithdrawals.Where(w => w.Status == WithdrawalStatus.Pending);
        var approved = _db.PensionWithdrawals.Where(w => w.Status == WithdrawalStatus.Approved);
        var credits = await _db.PensionTransactions.Where(t => t.Type == PensionTxnType.Credit).SumAsync(t => (decimal?)t.Amount) ?? 0;
        var debits = await _db.PensionTransactions.Where(t => t.Type == PensionTxnType.Debit).SumAsync(t => (decimal?)t.Amount) ?? 0;
        var lastPeriod = await _db.PensionTransactions.Where(t => t.Period != null).OrderByDescending(t => t.Period).Select(t => t.Period).FirstOrDefaultAsync();
        return Ok(new PensionAdminStatsDto(
            await pending.CountAsync(), await pending.SumAsync(w => (decimal?)w.Amount) ?? 0,
            await approved.CountAsync(), await approved.SumAsync(w => (decimal?)w.Amount) ?? 0,
            await _db.PensionWithdrawals.Where(w => w.Status == WithdrawalStatus.Paid && w.PaidAt >= monthStart).SumAsync(w => (decimal?)w.Amount) ?? 0,
            credits - debits,
            await _db.Customers.CountAsync(c => c.PensionId != null),
            lastPeriod));
    }

    [HttpGet("withdrawals")]
    public async Task<ActionResult<PagedResult<PensionWithdrawalDto>>> List([FromQuery] PageQuery q)
    {
        var query = _db.PensionWithdrawals.AsNoTracking().Include(w => w.Customer).Include(w => w.BankAccount).AsQueryable();
        var status = ParseEnum<WithdrawalStatus>(q.Status);
        if (status != null) query = query.Where(w => w.Status == status);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(w => (w.WithdrawalNumber != null && w.WithdrawalNumber.Contains(s)) || w.Customer!.FullName.Contains(s)
                || (w.Customer.CustomerCode != null && w.Customer.CustomerCode.Contains(s))
                || (w.Customer.PensionId != null && w.Customer.PensionId.Contains(s))
                || (w.Reference != null && w.Reference.Contains(s)));
        }
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(w => w.RequestedAt).ThenByDescending(w => w.Id).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<PensionWithdrawalDto>(items.Select(x => PensionAccountService.ToDto(x)).ToList(), total, q.Page, q.PageSize));
    }

    /// <summary>A customer's pension ledger (credits and withdrawals), newest first.</summary>
    [HttpGet("customers/{customerId:int}/transactions")]
    public async Task<ActionResult<PagedResult<PensionTransactionDto>>> CustomerTransactions(int customerId, [FromQuery] PageQuery q)
    {
        var query = _db.PensionTransactions.AsNoTracking().Include(t => t.Withdrawal).Where(t => t.CustomerId == customerId);
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).Skip(skip).Take(take).ToListAsync();
        return Ok(new PagedResult<PensionTransactionDto>(items.Select(x => PensionAccountService.ToDto(x)).ToList(), total, q.Page, q.PageSize));
    }

    /// <summary>Approves a pending request: the amount is debited from the pension balance in the same transaction.</summary>
    [HttpPost("withdrawals/{id:int}/approve")]
    public async Task<ActionResult<MessageResponse>> Approve(int id)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var w = await _db.PensionWithdrawals.Include(x => x.Customer).Include(x => x.BankAccount).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new AppException("Withdrawal not found.", 404);
        if (w.Status != WithdrawalStatus.Pending) throw new AppException("Only pending requests can be approved.");
        if (w.Customer!.Status != AccountStatus.Active) throw new AppException("The customer's account is not active.");
        if (w.BankAccount is not { Status: VerificationStatus.Verified, IsDeleted: false })
            throw new AppException("The bank account is no longer verified. Reject the request or ask the customer to fix the account.");

        var balance = await _pension.BalanceAsync(w.CustomerId);
        if (w.Amount > balance)
            throw new AppException($"The pension balance (BDT {balance:N2}) is lower than the requested BDT {w.Amount:N2}.");

        var now = DateTime.UtcNow;
        w.Status = WithdrawalStatus.Approved;
        w.ReviewedAt = now;
        w.ReviewedById = CurrentUserId;
        _db.PensionTransactions.Add(new PensionTransaction
        {
            CustomerId = w.CustomerId, Type = PensionTxnType.Debit, Amount = w.Amount, BalanceAfter = balance - w.Amount,
            Description = $"Withdrawal {w.WithdrawalNumber} to {w.BankAccount.BankName} {Mask.Tail(w.BankAccount.AccountNumber)}",
            WithdrawalId = w.Id, CreatedAt = now, CreatedById = CurrentUserId
        });
        _audit.Log("Withdrawal.Approved", nameof(PensionWithdrawal), id.ToString(), $"{w.WithdrawalNumber} BDT {w.Amount:N2}");
        _notify.Notify(w.Customer.UserId, "Withdrawal approved",
            $"Your request {w.WithdrawalNumber} for BDT {w.Amount:N2} was approved. The money will be sent to your bank account soon.",
            "টাকা তোলার অনুরোধ অনুমোদিত", $"আপনার অনুরোধ {w.WithdrawalNumber} (BDT {w.Amount:N2}) অনুমোদিত হয়েছে। শিগগিরই টাকা ব্যাংকে পাঠানো হবে।",
            "success", "/app/pension", sendEmail: true);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Withdrawal approved and the balance debited."));
    }

    [HttpPost("withdrawals/{id:int}/reject")]
    public async Task<ActionResult<MessageResponse>> Reject(int id, ReasonRequest req)
    {
        var w = await _db.PensionWithdrawals.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new AppException("Withdrawal not found.", 404);
        if (w.Status != WithdrawalStatus.Pending) throw new AppException("Only pending requests can be rejected.");
        w.Status = WithdrawalStatus.Rejected;
        w.RejectionReason = req.Reason.Trim();
        w.ReviewedAt = DateTime.UtcNow;
        w.ReviewedById = CurrentUserId;
        _audit.Log("Withdrawal.Rejected", nameof(PensionWithdrawal), id.ToString(), $"{w.WithdrawalNumber}: {w.RejectionReason}");
        _notify.Notify(w.Customer!.UserId, "Withdrawal rejected",
            $"Your request {w.WithdrawalNumber} for BDT {w.Amount:N2} was rejected: {w.RejectionReason}",
            "টাকা তোলার অনুরোধ বাতিল", $"আপনার অনুরোধ {w.WithdrawalNumber} (BDT {w.Amount:N2}) বাতিল করা হয়েছে: {w.RejectionReason}",
            "danger", "/app/pension", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Withdrawal rejected."));
    }

    /// <summary>Records that the approved amount was sent to the bank (no bank API in the demo: the admin types the reference).</summary>
    [HttpPost("withdrawals/{id:int}/mark-paid")]
    public async Task<ActionResult<MessageResponse>> MarkPaid(int id, ReferenceRequest req)
    {
        var w = await _db.PensionWithdrawals.Include(x => x.Customer).Include(x => x.BankAccount).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new AppException("Withdrawal not found.", 404);
        if (w.Status != WithdrawalStatus.Approved) throw new AppException("Only approved withdrawals can be marked as paid.");
        w.Status = WithdrawalStatus.Paid;
        w.Reference = req.Reference.Trim();
        w.PaidAt = DateTime.UtcNow;
        w.PaidById = CurrentUserId;
        _audit.Log("Withdrawal.Paid", nameof(PensionWithdrawal), id.ToString(), $"{w.WithdrawalNumber} BDT {w.Amount:N2} ref {w.Reference}");
        _notify.Notify(w.Customer!.UserId, "Pension money sent",
            $"BDT {w.Amount:N2} ({w.WithdrawalNumber}) was sent to your {w.BankAccount?.BankName} account ending {Mask.Tail(w.BankAccount?.AccountNumber, 4)}. Reference {w.Reference}.",
            "পেনশনের টাকা পাঠানো হয়েছে", $"BDT {w.Amount:N2} ({w.WithdrawalNumber}) আপনার ব্যাংক অ্যাকাউন্টে পাঠানো হয়েছে। রেফারেন্স {w.Reference}।",
            "success", "/app/pension", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Withdrawal marked as paid."));
    }

    /// <summary>Credits one month of pension to every linked pensioner (safe to run twice: a month is credited once).</summary>
    [HttpPost("credit-month")]
    public async Task<ActionResult<CreditMonthResult>> CreditMonth(CreditMonthRequest req)
    {
        var (result, credited) = await _pension.CreditMonthAsync(req.Year, req.Month, CurrentUserId);
        foreach (var (userId, amount, balance) in credited)
            _notify.Notify(userId, "Monthly pension credited",
                $"BDT {amount:N2} pension for {result.Period} was added. Your pension balance is BDT {balance:N2}.",
                "মাসিক পেনশন জমা হয়েছে", $"{result.Period} মাসের পেনশন BDT {amount:N2} জমা হয়েছে। বর্তমান ব্যালেন্স BDT {balance:N2}।",
                "success", "/app/pension");
        _audit.Log("Pension.MonthCredited", nameof(PensionTransaction), result.Period,
            $"{result.Credited} credited, {result.AlreadyCredited} already credited, BDT {result.Total:N2}");
        await _db.SaveChangesAsync();
        return Ok(result);
    }
}
