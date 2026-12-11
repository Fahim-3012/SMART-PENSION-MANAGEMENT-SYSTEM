using System.ComponentModel.DataAnnotations;
using SmartPension.Api.Models;

namespace SmartPension.Api.DTOs;

// ---------------- Pension account (balance, ledger, withdrawals) ----------------

/// <summary>The pensioner's pension account as shown on the Pension &amp; withdrawals page.</summary>
public record PensionAccountDto(
    bool Linked, string? PensionId, decimal MonthlyPension,
    decimal Balance, decimal PendingAmount, decimal Available,
    decimal TotalCredited, decimal TotalWithdrawn, DateTime? LastCreditAt,
    decimal MinWithdrawal, decimal MaxWithdrawal,
    bool KycVerified, bool HasVerifiedBank, bool AccountActive);

public record PensionTransactionDto(
    int Id, PensionTxnType Type, decimal Amount, decimal BalanceAfter, string Description, string? Period,
    int? WithdrawalId, string? WithdrawalNumber, DateTime CreatedAt);

public record PensionWithdrawalDto(
    int Id, string? WithdrawalNumber, int CustomerId, string? CustomerName, string? CustomerCode, string? PensionId,
    decimal Amount, WithdrawalStatus Status, string? Note, string? RejectionReason,
    string BankName, string AccountNumber,
    DateTime RequestedAt, DateTime? ReviewedAt, DateTime? PaidAt, string? Reference, DateTime? CancelledAt);

public class WithdrawalRequest
{
    [Range(1.0, 100000000.0, ErrorMessage = "Enter an amount of at least 1 taka.")]
    public decimal Amount { get; set; }

    [Required(ErrorMessage = "Choose the bank account to receive the money.")]
    [Range(1, int.MaxValue, ErrorMessage = "Choose the bank account to receive the money.")]
    public int? BankAccountId { get; set; }

    [MaxLength(300)] public string? Note { get; set; }
}

public class CreditMonthRequest
{
    [Range(2000, 2100)] public int Year { get; set; }
    [Range(1, 12)] public int Month { get; set; }
}

public record CreditMonthResult(string Period, int Credited, int AlreadyCredited, decimal Total, string Message);

public record PensionAdminStatsDto(
    int PendingCount, decimal PendingAmount, int ApprovedCount, decimal ApprovedAmount,
    decimal PaidThisMonth, decimal TotalBalance, int LinkedCustomers, string? LastCreditedPeriod);
