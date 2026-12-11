using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Controllers.Admin;

/// <summary>Pensioner registry (master list): browse, CSV import, activate / deactivate.</summary>
[Route("api/admin/registry")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminRegistryController : ApiControllerBase
{
    private readonly AppDbContext _db;
    private readonly RegistryService _registry;
    private readonly AuditService _audit;

    public AdminRegistryController(AppDbContext db, RegistryService registry, AuditService audit)
    {
        _db = db; _registry = registry; _audit = audit;
    }

    [HttpGet("stats")]
    public async Task<ActionResult<RegistryStats>> Stats() => Ok(new RegistryStats(
        await _db.PensionRecords.CountAsync(),
        await _db.PensionRecords.CountAsync(r => r.ClaimedByCustomerId != null),
        await _db.PensionRecords.CountAsync(r => r.IsActive && r.ClaimedByCustomerId == null),
        await _db.PensionRecords.CountAsync(r => !r.IsActive),
        await _db.AuditLogs.Where(a => a.Action == "Registry.Imported").MaxAsync(a => (DateTime?)a.CreatedAt)));

    /// <summary>status = claimed | unclaimed | inactive (empty = all).</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<PensionRecordDto>>> List([FromQuery] PageQuery q, [FromQuery] string? pensionType)
    {
        var query = _db.PensionRecords.AsNoTracking().AsQueryable();
        query = q.Status switch
        {
            "claimed" => query.Where(r => r.ClaimedByCustomerId != null),
            "unclaimed" => query.Where(r => r.IsActive && r.ClaimedByCustomerId == null),
            "inactive" => query.Where(r => !r.IsActive),
            _ => query
        };
        if (ParseEnum<PensionType>(pensionType) is { } pt) query = query.Where(r => r.PensionType == pt);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(r => r.PensionId.Contains(s) || r.FullName.Contains(s) || r.NidNumber.Contains(s)
                || (r.EmployeeId != null && r.EmployeeId.Contains(s)) || r.FormerOrganization.Contains(s) || (r.Phone != null && r.Phone.Contains(s)));
        }
        query = (q.SortBy, q.SortDesc) switch
        {
            ("name", false) => query.OrderBy(r => r.FullName),
            ("name", true) => query.OrderByDescending(r => r.FullName),
            ("amount", false) => query.OrderBy(r => r.MonthlyPensionAmount),
            ("amount", true) => query.OrderByDescending(r => r.MonthlyPensionAmount),
            ("pensionId", true) => query.OrderByDescending(r => r.PensionId),
            _ => query.OrderBy(r => r.PensionId)
        };
        var total = await query.CountAsync();
        var (skip, take) = Paging(q);
        var items = await query.Skip(skip).Take(take).ToListAsync();
        var ids = items.Where(r => r.ClaimedByCustomerId != null).Select(r => r.ClaimedByCustomerId!.Value).ToList();
        var codes = await _db.Customers.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.CustomerCode);
        return Ok(new PagedResult<PensionRecordDto>(
            items.Select(r => RegistryService.ToDto(r, r.ClaimedByCustomerId is int id ? codes.GetValueOrDefault(id) : null)).ToList(),
            total, q.Page, q.PageSize));
    }

    [HttpGet("template")]
    public IActionResult Template()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(RegistryService.TemplateCsv())).ToArray();
        return File(bytes, "text/csv", "pensioner-registry-template.csv");
    }

    /// <summary>Upload a CSV. dryRun=true validates and reports without saving anything.</summary>
    [HttpPost("import")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ImportResult>> Import(IFormFile file, [FromQuery] bool dryRun = false)
    {
        if (file is null || file.Length == 0) throw new AppException("Choose a CSV file to import.");
        if (file.Length > 5 * 1024 * 1024) throw new AppException("The file must be smaller than 5 MB.");
        if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            throw new AppException("Only .csv files are accepted. In Excel use File → Save As → CSV UTF-8.");
        await using var stream = file.OpenReadStream();
        return Ok(await _registry.ImportAsync(stream, dryRun, Path.GetFileName(file.FileName)));
    }

    /// <summary>An inactive record can no longer be used to sign in. Existing accounts stay (suspend them from Customers).</summary>
    [HttpPost("{id:int}/toggle-active")]
    public async Task<ActionResult<MessageResponse>> ToggleActive(int id)
    {
        var record = await _db.PensionRecords.FirstOrDefaultAsync(r => r.Id == id) ?? throw new AppException("Record not found.", 404);
        record.IsActive = !record.IsActive;
        record.UpdatedAt = DateTime.UtcNow;
        _audit.Log(record.IsActive ? "Registry.RecordActivated" : "Registry.RecordDeactivated", nameof(PensionRecord), id.ToString(), record.PensionId);
        await _db.SaveChangesAsync();
        return Ok(new MessageResponse(record.IsActive ? "Record activated." : "Record deactivated. It can no longer be used to sign in."));
    }
}
