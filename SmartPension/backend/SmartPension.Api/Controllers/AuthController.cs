using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

[Route("api/auth")]
public class AuthController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly TokenService _tokens;
    private readonly AuditService _audit;
    private readonly NotificationService _notify;
    private readonly EmailService _email;
    private readonly SettingsService _settings;
    private readonly PensionLoginService _pensionLogin;

    public AuthController(AppDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        TokenService tokens, AuditService audit, NotificationService notify, EmailService email, SettingsService settings,
        PensionLoginService pensionLogin)
    {
        _db = db; _users = users; _signIn = signIn; _tokens = tokens; _audit = audit; _notify = notify; _email = email; _settings = settings;
        _pensionLogin = pensionLogin;
    }

    /// <summary>Pensioner sign-in, step 1: Pension ID + NID + date of birth. Sends an OTP to the registry phone. (Staff sign in with email + password.)</summary>
    [HttpPost("pension/start")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<PensionOtpChallenge>> PensionStart(PensionLoginStartRequest req)
        => Ok(await _pensionLogin.StartAsync(req));

    /// <summary>Pensioner sign-in, step 2: the OTP. The first sign-in opens the customer account from the registry record.</summary>
    [HttpPost("pension/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> PensionVerify(PensionLoginVerifyRequest req)
    {
        var user = await _pensionLogin.VerifyAsync(req);
        await _notify.FlushEmailsAsync();
        return Ok(await BuildAuthResponse(user));
    }

    /// <summary>Customer self-registration. The account is active at once; identity (KYC) is verified later by an admin.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var dob = req.DateOfBirth!.Value.Date;
        var age = PremiumCalculator.AgeOn(dob, DateTime.UtcNow);
        if (age < 18 || age > 100) return ValidationField(nameof(req.DateOfBirth), "You must be at least 18 years old to register.");
        if (await _users.FindByEmailAsync(email) != null)
            return ValidationField(nameof(req.Email), "An account with this email already exists.");
        if (await _db.Customers.AnyAsync(c => c.NidNumber == req.NidNumber))
            return ValidationField(nameof(req.NidNumber), "An account already exists for this NID. Please sign in or reset your password.");
        if (await _db.Customers.AnyAsync(c => c.Phone == req.Phone))
            return ValidationField(nameof(req.Phone), "This mobile number is already used by another account.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var user = new ApplicationUser
        {
            UserName = email, Email = email, FullName = req.FullName.Trim(), PhoneNumber = req.Phone,
            PreferredLanguage = req.PreferredLanguage == "bn" ? "bn" : "en"
        };
        var created = await _users.CreateAsync(user, req.Password);
        if (!created.Succeeded)
        {
            foreach (var e in created.Errors) ModelState.AddModelError(nameof(req.Password), e.Description);
            return ValidationProblem(ModelState);
        }
        await _users.AddToRoleAsync(user, Roles.Customer);

        var customer = new Customer
        {
            UserId = user.Id, FullName = user.FullName, FullNameBn = string.IsNullOrWhiteSpace(req.FullNameBn) ? null : req.FullNameBn.Trim(),
            NidNumber = req.NidNumber, DateOfBirth = dob, Gender = req.Gender!.Value, Phone = req.Phone, Address = req.Address.Trim(),
            Occupation = req.Occupation.Trim(), MonthlyIncome = req.MonthlyIncome, Status = AccountStatus.Active
        };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        customer.CustomerCode = Numbering.Code("CUS", customer.Id);

        _notify.Notify(user.Id, "Welcome to Smart Pension",
            $"Your customer number is {customer.CustomerCode}. Next: verify your email and identity, then browse insurance plans.",
            "স্মার্ট পেনশনে স্বাগতম",
            $"আপনার গ্রাহক নম্বর {customer.CustomerCode}। এরপর ইমেইল ও পরিচয় যাচাই করুন, তারপর বিমা পরিকল্পনা দেখুন।",
            "success", "/app/dashboard");
        _audit.Log("Customer.Registered", nameof(Customer), customer.Id.ToString(), customer.CustomerCode, user.Id, email);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        await SendVerificationEmailAsync(user);

        if (await _settings.GetBoolAsync(SettingKeys.RequireEmailVerification, false))
            return StatusCode(StatusCodes.Status202Accepted, new
            {
                message = "Account created. We sent a verification link to your email. Please confirm it, then sign in.",
                code = "EMAIL_NOT_VERIFIED"
            });
        return Ok(await BuildAuthResponse(user));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await _users.FindByEmailAsync(email);
        if (user == null)
            throw new AppException("Invalid email or password.", StatusCodes.Status401Unauthorized);

        var result = await _signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            _audit.Log("Auth.LockedOut", "User", user.Id, null, user.Id, email);
            _notify.Notify(user.Id, "Account temporarily locked",
                "Your account was locked for 15 minutes after several failed sign-in attempts. If this wasn't you, change your password.",
                "অ্যাকাউন্ট সাময়িকভাবে লক", "বারবার ভুল পাসওয়ার্ডের কারণে আপনার অ্যাকাউন্ট ১৫ মিনিটের জন্য লক করা হয়েছে।", "danger", sendEmail: true);
            await _db.SaveChangesAsync();
            await _notify.FlushEmailsAsync();
            throw new AppException("Too many failed attempts. Your account is locked for 15 minutes.", StatusCodes.Status423Locked);
        }
        if (!result.Succeeded)
        {
            _audit.Log("Auth.LoginFailed", "User", user.Id, req.Portal, user.Id, email);
            await _db.SaveChangesAsync();
            throw new AppException("Invalid email or password.", StatusCodes.Status401Unauthorized);
        }
        if (!user.IsActive)
            throw new AppException("This account is suspended or deactivated. Please contact customer care.", StatusCodes.Status403Forbidden);

        var roles = await _users.GetRolesAsync(user);
        if (!string.IsNullOrEmpty(req.Portal) && !PortalAllows(req.Portal, roles))
        {
            _audit.Log("Auth.WrongPortal", "User", user.Id, req.Portal, user.Id, email);
            await _db.SaveChangesAsync();
            throw new AppException($"This account cannot sign in on the {PortalName(req.Portal)} login. Please use the {PortalName(PortalFor(roles))} login.",
                StatusCodes.Status403Forbidden);
        }
        if (roles.Contains(Roles.Customer) && !user.EmailConfirmed && await _settings.GetBoolAsync(SettingKeys.RequireEmailVerification, false))
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Please verify your email address first. Check your inbox or request a new link.",
                code = "EMAIL_NOT_VERIFIED"
            });

        user.LastLoginAt = DateTime.UtcNow;
        await _users.UpdateAsync(user);
        _audit.Log("Auth.Login", "User", user.Id, PortalFor(roles), user.Id, email);
        await _db.SaveChangesAsync();
        return Ok(await BuildAuthResponse(user));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me()
    {
        var user = await _users.FindByIdAsync(CurrentUserId)
            ?? throw new AppException("User not found.", StatusCodes.Status401Unauthorized);
        if (!user.IsActive) throw new AppException("This account has been deactivated.", StatusCodes.Status401Unauthorized);
        return Ok(await BuildUserDto(user));
    }

    [HttpGet("login-history")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<LoginHistoryItem>>> LoginHistory()
        => Ok(await _db.AuditLogs.Where(a => a.UserId == CurrentUserId && a.Action.StartsWith("Auth."))
            .OrderByDescending(a => a.CreatedAt).Take(30)
            .Select(a => new LoginHistoryItem(a.Action, a.IpAddress, a.UserAgent, a.CreatedAt)).ToListAsync());

    [HttpPost("change-password")]
    [Authorize]
    public async Task<ActionResult<MessageResponse>> ChangePassword(ChangePasswordRequest req)
    {
        var user = await _users.FindByIdAsync(CurrentUserId) ?? throw new AppException("User not found.", 404);
        // Accounts opened from the pensioner registry have no password yet: the first "change" sets one.
        var hasPassword = await _users.HasPasswordAsync(user);
        if (hasPassword && string.IsNullOrEmpty(req.CurrentPassword))
            return ValidationField(nameof(req.CurrentPassword), "Current password is required.");
        var result = hasPassword
            ? await _users.ChangePasswordAsync(user, req.CurrentPassword!, req.NewPassword)
            : await _users.AddPasswordAsync(user, req.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Code == "PasswordMismatch" ? nameof(req.CurrentPassword) : nameof(req.NewPassword),
                    e.Code == "PasswordMismatch" ? "Current password is incorrect." : e.Description);
            return ValidationProblem(ModelState);
        }
        _audit.Log("Auth.PasswordChanged", "User", user.Id);
        _notify.Notify(user.Id, "Password changed", "Your password was changed. If this wasn't you, contact customer care immediately.",
            "পাসওয়ার্ড পরিবর্তন হয়েছে", "আপনার পাসওয়ার্ড পরিবর্তন করা হয়েছে। এটি আপনি না করে থাকলে এখনই যোগাযোগ করুন।", "warning", sendEmail: true);
        await _db.SaveChangesAsync();
        await _notify.FlushEmailsAsync();
        return Ok(new MessageResponse("Password changed successfully."));
    }

    [HttpPut("preferences")]
    [Authorize]
    public async Task<ActionResult<UserDto>> UpdatePreferences(PreferencesRequest req)
    {
        var user = await _users.FindByIdAsync(CurrentUserId) ?? throw new AppException("User not found.", 404);
        user.PreferredLanguage = req.Language;
        await _users.UpdateAsync(user);
        return Ok(await BuildUserDto(user));
    }

    /// <summary>Staff (agent, officer, admin) update their display name and phone. Customers use /api/customer/profile.</summary>
    [HttpPut("profile")]
    [Authorize(Policy = Policies.Staff)]
    public async Task<ActionResult<UserDto>> UpdateProfile(UpdateNameRequest req)
    {
        var user = await _users.FindByIdAsync(CurrentUserId) ?? throw new AppException("User not found.", 404);
        user.FullName = req.FullName.Trim();
        if (!string.IsNullOrWhiteSpace(req.Phone)) user.PhoneNumber = req.Phone;
        await _users.UpdateAsync(user);
        var agent = await _db.Agents.FirstOrDefaultAsync(a => a.UserId == user.Id);
        if (agent != null) { agent.FullName = user.FullName; if (!string.IsNullOrWhiteSpace(req.Phone)) agent.Phone = req.Phone; }
        var officer = await _db.ClaimOfficers.FirstOrDefaultAsync(o => o.UserId == user.Id);
        if (officer != null) { officer.FullName = user.FullName; if (!string.IsNullOrWhiteSpace(req.Phone)) officer.Phone = req.Phone; }
        _audit.Log("User.ProfileUpdated", "User", user.Id);
        await _db.SaveChangesAsync();
        return Ok(await BuildUserDto(user));
    }

    /// <summary>Always answers the same way so the endpoint cannot be used to discover registered emails.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<MessageResponse>> ForgotPassword(ForgotPasswordRequest req)
    {
        var user = await _users.FindByEmailAsync(req.Email.Trim().ToLowerInvariant());
        if (user is { IsActive: true })
        {
            var token = await _users.GeneratePasswordResetTokenAsync(user);
            var link = $"{_email.Settings.FrontendUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";
            await _email.SendAsync(user.Email!, "Reset your Smart Pension password",
                $"Dear {user.FullName},\n\nUse this link to set a new password (valid for a limited time):\n{link}\n\nIf you did not ask for this, ignore this email.");
            _audit.Log("Auth.PasswordResetRequested", "User", user.Id, null, user.Id, user.Email);
            await _db.SaveChangesAsync();
        }
        return Ok(new MessageResponse("If an account exists for this email, a password reset link has been sent."));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<MessageResponse>> ResetPassword(ResetPasswordRequest req)
    {
        var user = await _users.FindByEmailAsync(req.Email.Trim().ToLowerInvariant())
            ?? throw new AppException("This reset link is not valid. Please request a new one.");
        var result = await _users.ResetPasswordAsync(user, req.Token, req.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "InvalidToken"))
                throw new AppException("This reset link is invalid or has expired. Please request a new one.");
            foreach (var e in result.Errors) ModelState.AddModelError(nameof(req.NewPassword), e.Description);
            return ValidationProblem(ModelState);
        }
        // A reset link proves ownership of the mailbox.
        if (!user.EmailConfirmed) { user.EmailConfirmed = true; await _users.UpdateAsync(user); }
        await _users.SetLockoutEndDateAsync(user, null);
        await _users.ResetAccessFailedCountAsync(user);
        _audit.Log("Auth.PasswordReset", "User", user.Id, null, user.Id, user.Email);
        _notify.Notify(user.Id, "Password reset", "Your password was reset using the email link.",
            "পাসওয়ার্ড রিসেট", "ইমেইল লিংকের মাধ্যমে আপনার পাসওয়ার্ড রিসেট করা হয়েছে।", "warning");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Your password has been reset. You can sign in now."));
    }

    [HttpPost("verify-email")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<MessageResponse>> VerifyEmail(VerifyEmailRequest req)
    {
        var user = await _users.FindByIdAsync(req.UserId) ?? throw new AppException("This verification link is not valid.");
        if (user.EmailConfirmed) return Ok(new MessageResponse("Your email is already verified."));
        var result = await _users.ConfirmEmailAsync(user, req.Token);
        if (!result.Succeeded) throw new AppException("This verification link is invalid or has expired. Please request a new one.");
        _audit.Log("Auth.EmailVerified", "User", user.Id, null, user.Id, user.Email);
        _notify.Notify(user.Id, "Email verified", "Thank you. Your email address is verified.",
            "ইমেইল যাচাই সম্পন্ন", "ধন্যবাদ। আপনার ইমেইল ঠিকানা যাচাই করা হয়েছে।", "success");
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse("Your email is verified. Thank you!"));
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<MessageResponse>> ResendVerification(ForgotPasswordRequest req)
    {
        var user = await _users.FindByEmailAsync(req.Email.Trim().ToLowerInvariant());
        if (user is { EmailConfirmed: false, IsActive: true }) await SendVerificationEmailAsync(user);
        return Ok(new MessageResponse("If the account exists and is not verified yet, a new verification link has been sent."));
    }

    private async Task SendVerificationEmailAsync(ApplicationUser user)
    {
        var token = await _users.GenerateEmailConfirmationTokenAsync(user);
        var link = $"{_email.Settings.FrontendUrl.TrimEnd('/')}/verify-email?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(token)}";
        try
        {
            await _email.SendAsync(user.Email!, "Verify your Smart Pension email",
                $"Dear {user.FullName},\n\nPlease confirm your email address by opening this link:\n{link}\n\nThank you,\nSmart Pension");
        }
        catch (Exception)
        {
            // Registration must not fail because the mail server is down; the user can resend later.
        }
    }

    private static bool PortalAllows(string portal, IList<string> roles) => portal switch
    {
        "admin" => roles.Contains(Roles.Admin) || roles.Contains(Roles.SuperAdmin),
        "agent" => roles.Contains(Roles.Agent),
        "officer" => roles.Contains(Roles.ClaimOfficer),
        _ => roles.Contains(Roles.Customer)
    };

    private static string PortalFor(IList<string> roles) =>
        roles.Contains(Roles.Admin) || roles.Contains(Roles.SuperAdmin) ? "admin"
        : roles.Contains(Roles.ClaimOfficer) ? "officer"
        : roles.Contains(Roles.Agent) ? "agent" : "customer";

    private static string PortalName(string portal) => portal switch
    {
        "admin" => "admin", "agent" => "agent", "officer" => "claim officer", _ => "customer"
    };

    private async Task<UserDto> BuildUserDto(ApplicationUser user)
    {
        var roles = await _users.GetRolesAsync(user);
        var c = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id);
        var a = await _db.Agents.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id);
        var o = await _db.ClaimOfficers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id);
        var status = c?.Status.ToString() ?? a?.Status.ToString() ?? o?.Status.ToString();
        return new UserDto(user.Id, user.Email ?? string.Empty, user.FullName, roles, user.PreferredLanguage, user.EmailConfirmed,
            c?.Id, c?.CustomerCode, a?.Id, a?.AgentCode, o?.Id, o?.OfficerCode, status, c?.KycStatus.ToString(),
            user.LastLoginAt, user.CreatedAt, !string.IsNullOrEmpty(user.PasswordHash), c?.PensionId);
    }

    private async Task<AuthResponse> BuildAuthResponse(ApplicationUser user)
    {
        var (token, expires) = await _tokens.CreateTokenAsync(user);
        return new AuthResponse(token, expires, await BuildUserDto(user));
    }
}
