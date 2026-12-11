using System.ComponentModel.DataAnnotations;
using SmartPension.Api.Models;

namespace SmartPension.Api.DTOs;

public class LoginRequest
{
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, MaxLength(100)] public string Password { get; set; } = string.Empty;
    /// <summary>Which login page was used: customer, agent, officer or admin. The account must belong to that portal.</summary>
    [RegularExpression("^(customer|agent|officer|admin)$")] public string? Portal { get; set; }
}

public class RegisterRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [MaxLength(150)] public string? FullNameBn { get; set; }
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = string.Empty;
    [Required, Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string Phone { get; set; } = string.Empty;
    [Required, RegularExpression(@"^(\d{10}|\d{13}|\d{17})$", ErrorMessage = "NID must be 10, 13 or 17 digits.")]
    public string NidNumber { get; set; } = string.Empty;
    [Required] public DateTime? DateOfBirth { get; set; }
    [Required] public Gender? Gender { get; set; }
    [Required, StringLength(300, MinimumLength = 5)] public string Address { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string Occupation { get; set; } = string.Empty;
    [Range(0, 100_000_000)] public decimal? MonthlyIncome { get; set; }
    [Range(typeof(bool), "true", "true", ErrorMessage = "You must accept the Terms and Privacy Policy.")]
    public bool AcceptedTerms { get; set; }
    [MaxLength(5)] public string? PreferredLanguage { get; set; }
}

public class ForgotPasswordRequest
{
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = string.Empty;
    [Required, MaxLength(2000)] public string Token { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 8)] public string NewPassword { get; set; } = string.Empty;
    [Required, Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class VerifyEmailRequest
{
    [Required, MaxLength(255)] public string UserId { get; set; } = string.Empty;
    [Required, MaxLength(2000)] public string Token { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    /// <summary>Required unless the account has no password yet (opened from the pensioner registry).</summary>
    public string? CurrentPassword { get; set; }
    [Required, StringLength(100, MinimumLength = 8)] public string NewPassword { get; set; } = string.Empty;
    [Required, Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class PreferencesRequest
{
    [Required, RegularExpression("^(en|bn)$")] public string Language { get; set; } = "en";
}

public class UpdateNameRequest
{
    [Required, StringLength(150, MinimumLength = 3)] public string FullName { get; set; } = string.Empty;
    [RegularExpression(@"^(\+?880)?01[3-9]\d{8}$", ErrorMessage = "Enter a valid Bangladeshi mobile number.")]
    public string? Phone { get; set; }
}

public record UserDto(
    string Id, string Email, string FullName, IList<string> Roles, string PreferredLanguage, bool EmailConfirmed,
    int? CustomerId, string? CustomerCode, int? AgentId, string? AgentCode, int? OfficerId, string? OfficerCode,
    string? ProfileStatus, string? KycStatus, DateTime? LastLoginAt, DateTime CreatedAt, bool HasPassword, string? PensionId);

public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);

public record LoginHistoryItem(string Action, string? IpAddress, string? UserAgent, DateTime CreatedAt);
