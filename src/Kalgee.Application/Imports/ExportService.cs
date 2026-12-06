using System.Globalization;

using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;

namespace Kalgee.Application.Imports;

/// <summary>A master as a file in the columns of its template, so that it can be edited and imported again (TS-015 step 8).</summary>
public sealed class ExportService
{
    private readonly ImportDefinitionRegistry _definitions;
    private readonly ISpreadsheetWriter _writer;
    private readonly IAuditWriter _events;
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenant;
    private readonly IClock _clock;

    public ExportService(
        ImportDefinitionRegistry definitions, ISpreadsheetWriter writer, IAuditWriter events, ICurrentUser currentUser, ITenantContext tenant, IClock clock)
    {
        _definitions = definitions;
        _writer = writer;
        _events = events;
        _currentUser = currentUser;
        _tenant = tenant;
        _clock = clock;
    }

    public async Task<SpreadsheetFile> ExportAsync(string entity, string? format, string? q, CancellationToken cancellationToken)
    {
        var definition = _definitions.Get(entity);
        var type = ImportFormats.Parse(format);
        if (await definition.CountAsync(q, cancellationToken) > ImportLimits.MaxExportRows)
        {
            throw new BusinessRuleException(
                ImportProblemCodes.ExportTooLarge, $"There are more than {ImportLimits.MaxExportRows} records. Narrow the search and export again.");
        }

        var rows = await definition.ExportAsync(q, cancellationToken);
        var content = _writer.Write(type, entity, [.. definition.Columns.Select(c => c.Key)], rows);
        await _events.WriteAsync(
            new SecurityEvent(SecurityEvents.DataExport, _currentUser.UserId, _tenant.CompanyId)
            {
                Target = string.Create(CultureInfo.InvariantCulture, $"{entity} {ImportFormats.Extension(type)}, {rows.Count} rows"),
            },
            cancellationToken);
        return new SpreadsheetFile(
            content,
            ImportFormats.ContentType(type),
            string.Create(CultureInfo.InvariantCulture, $"{entity}-{_clock.UtcNow:yyyyMMdd}.{ImportFormats.Extension(type)}"));
    }
}
