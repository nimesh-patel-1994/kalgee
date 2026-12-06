using System.Text.Json;
using System.Text.Json.Serialization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Reference;

/// <summary>Contract schema <c>GstState</c>.</summary>
public sealed record GstStateDto(string Code, string Name)
{
    public bool IsUnionTerritory { get; init; }
}

/// <summary>Platform reference data used by forms (TS-005 step 8).</summary>
public sealed class ReferenceDataService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly IAppDbContext _db;

    public ReferenceDataService(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>Food, packaged goods, other: a fixed list of three.</summary>
    public async Task<PageResult<ComplianceProfileDto>> ListComplianceProfilesAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var rows = await _db.ComplianceProfiles.AsNoTracking().ToListAsync(cancellationToken);
        var items = rows.OrderBy(p => p.Code).Skip(request.Skip).Take(request.PageSize)
            .Select(p => new ComplianceProfileDto(p.Code, p.Name, JsonSerializer.Deserialize<List<ComplianceFieldDto>>(p.Fields, Json)!))
            .ToList();
        return PageResult<ComplianceProfileDto>.From(items, request, rows.Count);
    }

    public async Task<PageResult<GstStateDto>> ListGstStatesAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.GstStates.LongCountAsync(cancellationToken);
        var items = await _db.GstStates.AsNoTracking()
            .OrderBy(s => s.Code)
            .Skip(request.Skip).Take(request.PageSize)
            .Select(s => new GstStateDto(s.Code, s.Name) { IsUnionTerritory = s.IsUnionTerritory })
            .ToListAsync(cancellationToken);
        return PageResult<GstStateDto>.From(items, request, total);
    }
}
