using System.Text.Json;

using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;

using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Security;

/// <summary>
/// Writes security events to <c>audit_log</c> and to the structured log: event name, ids and a masked identifier only
/// (SEC-005, SEC-006). The row joins the caller's transaction when there is one.
/// </summary>
public sealed partial class SecurityEventWriter : IAuditWriter
{
    private readonly AppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly ILogger<SecurityEventWriter> _logger;

    public SecurityEventWriter(AppDbContext db, RequestContext request, IClock clock, ILogger<SecurityEventWriter> logger)
    {
        _db = db;
        _request = request;
        _clock = clock;
        _logger = logger;
    }

    public async Task WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(securityEvent);
        var companyId = securityEvent.CompanyId ?? (securityEvent.UserId == _request.UserId ? _request.CompanyId : null);
        LogEvent(securityEvent.Name, securityEvent.UserId, companyId, securityEvent.SessionId, securityEvent.MaskedIdentifier);

        var details = new Dictionary<string, object>();
        Add("sessionId", securityEvent.SessionId);
        Add("identifier", securityEvent.MaskedIdentifier);
        Add("target", securityEvent.Target);
        Add("reason", securityEvent.Reason);
        _db.AuditLog.Add(AuditEntries.Create(
            _request,
            _clock.UtcNow,
            companyId,
            securityEvent.EntityType,
            securityEvent.EntityId ?? securityEvent.UserId,
            securityEvent.Name,
            details.Count == 0 ? null : JsonSerializer.Serialize(details),
            securityEvent.Actor is { } actor ? (securityEvent.UserId, actor) : null));
        await _db.SaveChangesAsync(cancellationToken);

        void Add(string field, object? value)
        {
            if (value is not null)
            {
                details[field] = new Dictionary<string, object?> { ["old"] = null, ["new"] = value };
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Security event {SecurityEvent} (user {UserId}, company {CompanyId}, session {SessionId}, identifier {Identifier})")]
    private partial void LogEvent(string securityEvent, Guid? userId, Guid? companyId, Guid? sessionId, string? identifier);
}
