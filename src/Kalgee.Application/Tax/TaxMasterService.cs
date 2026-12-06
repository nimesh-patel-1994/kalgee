using System.Text.Json;
using System.Text.Json.Serialization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Tax;

/// <summary>The seeded tax master, read only (TS-014 steps 1 and 2).</summary>
public sealed class TaxMasterService
{
    /// <summary>The stored components name <see cref="SupplyType"/> as the contract does.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly IAppDbContext _db;

    public TaxMasterService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<PageResult<TaxSystemDto>> ListSystemsAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.TaxSystems.LongCountAsync(cancellationToken);
        var items = await _db.TaxSystems.AsNoTracking()
            .OrderBy(s => s.Code)
            .Skip(request.Skip).Take(request.PageSize)
            .Select(s => new TaxSystemDto(s.Id, s.Code, s.Name, s.CountryCode, s.Currency))
            .ToListAsync(cancellationToken);
        return PageResult<TaxSystemDto>.From(items, request, total);
    }

    /// <summary>The rates of a system, lowest first.</summary>
    public async Task<PageResult<TaxRateDto>> ListRatesAsync(int? page, int? pageSize, string? systemCode, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var system = await FindSystemAsync(systemCode, cancellationToken);
        var rates = _db.TaxRates.AsNoTracking().Where(r => r.TaxSystemId == system.Id);
        var total = await rates.LongCountAsync(cancellationToken);
        var rows = await rates.OrderBy(r => r.SortOrder).ThenBy(r => r.Code)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<TaxRateDto>.From(
            [.. rows.Select(r => new TaxRateDto(r.Id, system.Code, r.Code, r.Name, r.Rate, JsonSerializer.Deserialize<List<TaxComponentDto>>(r.Components, Json)!))],
            request,
            total);
    }

    /// <summary>TS-014.Q3: digits are the start of a code, anything else is searched in the descriptions.</summary>
    public async Task<PageResult<HsnCodeDto>> ListHsnCodesAsync(
        int? page, int? pageSize, string? q, string? systemCode, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var system = await FindSystemAsync(systemCode, cancellationToken);
        var codes = _db.HsnCodes.AsNoTracking().Where(h => h.TaxSystemId == system.Id);
        if (SearchTerm.Parse(q) is { } term)
        {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
            codes = term.All(char.IsAsciiDigit)
                ? codes.Where(h => h.Code.StartsWith(term))
                : codes.Where(h => h.Description.ToLower().Contains(term));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await codes.LongCountAsync(cancellationToken);
        var items = await codes.OrderBy(h => h.Code)
            .Skip(request.Skip).Take(request.PageSize)
            .Select(h => new HsnCodeDto(h.Code, h.Description))
            .ToListAsync(cancellationToken);
        return PageResult<HsnCodeDto>.From(items, request, total);
    }

    private async Task<TaxSystem> FindSystemAsync(string? systemCode, CancellationToken cancellationToken)
    {
        if (systemCode is { Length: > TaxSystem.MaxCodeLength })
        {
            throw new ValidationFailedException("systemCode", $"systemCode has at most {TaxSystem.MaxCodeLength} characters.");
        }

        var code = systemCode.TrimToNull() ?? TaxSystem.IndiaGst;
        return await _db.TaxSystems.AsNoTracking().FirstOrDefaultAsync(s => s.Code == code, cancellationToken)
            ?? throw new NotFoundException("There is no tax system with this code.");
    }
}
