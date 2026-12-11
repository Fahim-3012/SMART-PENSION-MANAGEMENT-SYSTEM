using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using QuestPDF.Infrastructure;
using SmartPension.Api.Data;
using SmartPension.Api.Middleware;
using SmartPension.Api.Models;
using SmartPension.Api.Controllers;
using SmartPension.Api.Services;

var builder = WebApplication.CreateBuilder(args);
// Local secrets (e.g. the Gemini API key) live in appsettings.Local.json, which is git-ignored.
// Environment variables are re-added after it so hosting settings (Render) still win.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
QuestPDF.Settings.License = LicenseType.Community;

// ---------- Database (MySQL + EF Core) ----------
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
var mySqlVersion = new MySqlServerVersion(Version.Parse(builder.Configuration["Database:MySqlVersion"] ?? "8.0.36"));
builder.Services.AddDbContext<AppDbContext>(o => o.UseMySql(connectionString, mySqlVersion));

// ---------- Identity ----------
builder.Services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.User.RequireUniqueEmail = true;
        o.Lockout.AllowedForNewUsers = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// ---------- JWT ----------
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be configured with at least 32 characters (use user-secrets or the Jwt__Key environment variable).");
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name
        };
    });

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin, Roles.SuperAdmin));
    o.AddPolicy(Policies.SuperAdminOnly, p => p.RequireRole(Roles.SuperAdmin));
    o.AddPolicy(Policies.CustomerOnly, p => p.RequireRole(Roles.Customer));
    o.AddPolicy(Policies.AgentOnly, p => p.RequireRole(Roles.Agent));
    o.AddPolicy(Policies.ClaimOfficerOnly, p => p.RequireRole(Roles.ClaimOfficer));
    o.AddPolicy(Policies.ClaimStaff, p => p.RequireRole(Roles.ClaimOfficer, Roles.Admin, Roles.SuperAdmin));
    o.AddPolicy(Policies.Staff, p => p.RequireRole(Roles.Agent, Roles.ClaimOfficer, Roles.Admin, Roles.SuperAdmin));
});

// ---------- Rate limiting for auth endpoints ----------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // The assistant may call a paid AI API: limit it per user (or per IP for visitors).
    o.AddPolicy("assistant", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// ---------- MVC / JSON ----------
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 26 * 1024 * 1024);

// ---------- CORS ----------
var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? new[] { "http://localhost:5173" };
var isDev = builder.Environment.IsDevelopment();
builder.Services.AddCors(o => o.AddPolicy("frontend", p =>
{
    if (isDev)
        // Development: allow any localhost / 127.0.0.1 port (Vite may move to 5174, 5175 … if 5173 is busy).
        p.SetIsOriginAllowed(origin => Uri.TryCreate(origin, UriKind.Absolute, out var u)
            && (u.Host == "localhost" || u.Host == "127.0.0.1"));
    else
        p.WithOrigins(origins);
    p.AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Content-Disposition");
}));

// ---------- Swagger ----------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Smart Pension Management System API", Version = "v1" });
    var scheme = new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    c.AddSecurityDefinition("Bearer", scheme);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement { [scheme] = Array.Empty<string>() });
});

// ---------- Behind a hosting proxy (Render, Azure, Nginx) ----------
// The proxy terminates HTTPS and forwards plain HTTP; trust its X-Forwarded-* headers so the app
// knows the original scheme and client IP (needed for HTTPS redirection and rate limiting).
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});

// ---------- App services ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<TokenService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<RegistryService>();
builder.Services.AddScoped<PensionLoginService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<PremiumCalculator>();
builder.Services.AddScoped<PolicyService>();
builder.Services.AddScoped<ClaimService>();
builder.Services.AddScoped<DetailBuilder>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<CustomerAccountService>();
builder.Services.AddScoped<PensionAccountService>();
builder.Services.AddSingleton<PaymentGatewaySandbox>();
builder.Services.AddScoped<AssistantService>();
builder.Services.AddChatAi(builder.Configuration); // Gemini (default), Groq or OpenAI, chosen by Ai:Provider
builder.Services.AddScoped<FileStorageService>();
builder.Services.AddSingleton<PdfService>();
// Daily job: overdue premiums, lapses, expiries, due and expiry reminders.
builder.Services.AddHostedService<PolicyMaintenanceService>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors("frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));

try
{
    await DbInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger);
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex,
        "Could not connect to / initialise the MySQL database. Check ConnectionStrings:DefaultConnection " +
        "(server, port, user, password) and that MySQL is running. The API will NOT start.");
    throw;
}

app.Run();
