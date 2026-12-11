using System.ComponentModel.DataAnnotations;
using SmartPension.Api.Models;

namespace SmartPension.Api.DTOs;

// ---------- Pensioner login (Pension ID + NID + date of birth → OTP) ----------
public class PensionLoginStartRequest
{
    [Required(ErrorMessage = "Pension ID is required."), StringLength(30)] public string PensionId { get; set; } = string.Empty;
    [Required(ErrorMessage = "NID number is required."), RegularExpression(@"^\s*(\d{10}|\d{13}|\d{17})\s*$", ErrorMessage = "NID must be 10, 13 or 17 digits.")]
    public string NidNumber { get; set; } = string.Empty;
    [Required(ErrorMessage = "Date of birth is required.")] public DateTime? DateOfBirth { get; set; }
}

public class PensionLoginVerifyRequest
{
    [Required] public string RequestId { get; set; } = string.Empty;
    [Required(ErrorMessage = "Enter the 6-digit code."), RegularExpression(@"^\d{6}$", ErrorMessage = "Enter the 6-digit code.")]
    public string Code { get; set; } = string.Empty;
}

/// <param name="DemoCode">Only filled when Otp:ShowCodeOnScreen is true (no SMS gateway in the demo).</param>
public record PensionOtpChallenge(string RequestId, string? MaskedPhone, DateTime ExpiresAt, int ValidMinutes, string FirstName, string? DemoCode);

// ---------- Registry (admin) ----------
public record ImportError(int Line, string PensionId, string Message);

public record ImportResult(bool DryRun, int Rows, int Created, int Updated, int Unchanged, int WithErrors, IReadOnlyList<ImportError> Errors);

public record PensionRecordDto(
    int Id, string PensionId, string FullName, string? FullNameBn, string NidNumber, DateTime DateOfBirth, Gender Gender,
    PensionType PensionType, string FormerOrganization, string Designation, string? EmployeeId, DateTime RetirementDate,
    decimal LastBasicSalary, decimal MonthlyPensionAmount, string? Phone, bool IsActive, int? ClaimedByCustomerId,
    string? CustomerCode, DateTime? ClaimedAt, string? ImportBatch, DateTime UpdatedAt);

public record RegistryStats(int Total, int Claimed, int Unclaimed, int Inactive, DateTime? LastImportAt);
