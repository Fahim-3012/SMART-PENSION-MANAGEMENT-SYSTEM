using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")
        ?? throw new AppException("Not authenticated.", StatusCodes.Status401Unauthorized);

    /// <summary>The main role of the signed-in user (used in audit details and decisions).</summary>
    protected string CurrentRole =>
        User.IsInRole(Roles.SuperAdmin) ? Roles.SuperAdmin
        : User.IsInRole(Roles.Admin) ? Roles.Admin
        : User.IsInRole(Roles.ClaimOfficer) ? Roles.ClaimOfficer
        : User.IsInRole(Roles.Agent) ? Roles.Agent
        : Roles.Customer;

    protected bool IsAdmin => User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin);

    protected static (int Skip, int Take) Paging(PageQuery q) => ((q.Page - 1) * q.PageSize, q.PageSize);

    protected static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) && Enum.TryParse<TEnum>(value, true, out var v) ? v : null;

    /// <summary>Streams a stored upload. PDFs and images open inline; the name is sanitised.</summary>
    protected IActionResult StoredFile(FileStorageService files, string? path, string contentType, string? fileName)
    {
        var stream = files.OpenRead(path) ?? throw new AppException("The file is missing on the server.", StatusCodes.Status404NotFound);
        return File(stream, contentType, FileStorageService.SafeName(fileName));
    }

    protected ActionResult ValidationField(string field, string message)
    {
        ModelState.AddModelError(field, message);
        return ValidationProblem(ModelState);
    }
}

/// <summary>Base for endpoints used by the signed-in customer (always scoped to their own data).</summary>
public abstract class CustomerControllerBase : ApiControllerBase
{
    protected readonly AppDbContext Db;
    protected CustomerControllerBase(AppDbContext db) => Db = db;

    protected async Task<Customer> GetCustomerAsync() =>
        await Db.Customers.FirstOrDefaultAsync(c => c.UserId == CurrentUserId)
        ?? throw new AppException("Customer profile not found.", StatusCodes.Status404NotFound);
}

/// <summary>Base for agent endpoints.</summary>
public abstract class AgentControllerBase : ApiControllerBase
{
    protected readonly AppDbContext Db;
    protected AgentControllerBase(AppDbContext db) => Db = db;

    protected async Task<Agent> GetAgentAsync()
    {
        var agent = await Db.Agents.FirstOrDefaultAsync(a => a.UserId == CurrentUserId)
            ?? throw new AppException("Agent profile not found.", StatusCodes.Status404NotFound);
        if (agent.Status != AccountStatus.Active) throw new AppException("Your agent account is suspended.", StatusCodes.Status403Forbidden);
        return agent;
    }
}

/// <summary>Base for claim officer endpoints.</summary>
public abstract class OfficerControllerBase : ApiControllerBase
{
    protected readonly AppDbContext Db;
    protected OfficerControllerBase(AppDbContext db) => Db = db;

    protected async Task<ClaimOfficer> GetOfficerAsync()
    {
        var officer = await Db.ClaimOfficers.FirstOrDefaultAsync(o => o.UserId == CurrentUserId)
            ?? throw new AppException("Claim officer profile not found.", StatusCodes.Status404NotFound);
        if (officer.Status != AccountStatus.Active) throw new AppException("Your officer account is suspended.", StatusCodes.Status403Forbidden);
        return officer;
    }
}
