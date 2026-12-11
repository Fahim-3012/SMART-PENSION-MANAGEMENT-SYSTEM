using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers;

/// <summary>Public product catalogue: insurance types, plans, premium quotes and customer-care details.</summary>
[Route("api/catalog")]
[AllowAnonymous]
public class CatalogController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly PremiumCalculator _calculator;
    private readonly SettingsService _settings;

    public CatalogController(AppDbContext db, PremiumCalculator calculator, SettingsService settings)
    {
        _db = db; _calculator = calculator; _settings = settings;
    }

    [HttpGet("types")]
    public async Task<ActionResult<IEnumerable<InsuranceTypeDto>>> Types()
    {
        var types = await _db.InsuranceTypes.Where(t => t.IsActive).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
        var counts = await _db.InsurancePlans.Where(p => p.IsActive).GroupBy(p => p.InsuranceTypeId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        return Ok(types.Select(t => t.ToDto(counts.GetValueOrDefault(t.Id))));
    }

    [HttpGet("plans")]
    public async Task<ActionResult<IEnumerable<InsurancePlanDto>>> Plans([FromQuery] int? typeId, [FromQuery] string? type,
        [FromQuery] string? search)
    {
        var q = _db.InsurancePlans.Include(p => p.InsuranceType)
            .Where(p => p.IsActive && p.InsuranceType!.IsActive);
        if (typeId is > 0) q = q.Where(p => p.InsuranceTypeId == typeId);
        if (!string.IsNullOrWhiteSpace(type)) q = q.Where(p => p.InsuranceType!.Code == type.Trim().ToUpper());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(p => p.Name.Contains(s) || p.Description.Contains(s) || p.Code.Contains(s) || p.InsuranceType!.Name.Contains(s));
        }
        var list = await q.OrderBy(p => p.InsuranceType!.SortOrder).ThenBy(p => p.MinCoverage).ToListAsync();
        return Ok(list.Select(p => p.ToDto()));
    }

    [HttpGet("plans/{id:int}")]
    public async Task<ActionResult<InsurancePlanDto>> Plan(int id)
    {
        var plan = await _db.InsurancePlans.Include(p => p.InsuranceType).FirstOrDefaultAsync(p => p.Id == id && p.IsActive)
            ?? throw new AppException("Plan not found.", 404);
        return Ok(plan.ToDto());
    }

    /// <summary>Premium estimate. Signed-in customers are quoted with their own date of birth.</summary>
    [HttpPost("quote")]
    public async Task<ActionResult<PremiumQuote>> Quote(QuoteRequest req)
    {
        var plan = await _db.InsurancePlans.Include(p => p.InsuranceType).FirstOrDefaultAsync(p => p.Id == req.PlanId)
            ?? throw new AppException("Plan not found.", 404);
        DateTime? dob = req.DateOfBirth;
        if (User.Identity?.IsAuthenticated == true && User.IsInRole(Roles.Customer))
        {
            var userId = CurrentUserId;
            dob = await _db.Customers.Where(c => c.UserId == userId).Select(c => (DateTime?)c.DateOfBirth).FirstOrDefaultAsync() ?? dob;
        }
        if (dob is null) return ValidationField(nameof(req.DateOfBirth), "Enter a date of birth to calculate the premium.");
        return Ok(await _calculator.QuoteAsync(plan, req.CoverageAmount, req.PaymentFrequency!.Value, dob.Value));
    }

    [HttpGet("support")]
    public async Task<ActionResult<SupportInfoDto>> Support()
    {
        string? Clean(string v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        return Ok(new SupportInfoDto(Clean(await _settings.GetAsync(SettingKeys.SupportPhone)),
            Clean(await _settings.GetAsync(SettingKeys.SupportEmail)), Clean(await _settings.GetAsync(SettingKeys.SupportHours))));
    }
}
