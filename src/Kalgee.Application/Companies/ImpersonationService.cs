using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

/// <summary>
/// 'Login as' a company (TS-006): a separate session of the Super Admin with an access token only, which ends on request or
/// when it expires. A suspended company can be entered for support;
/// a deleted one or one being offboarded cannot.
/// </summary>
[AllowCrossTenantQuery("Reads the Super Admin's own user row, which has no company.")]
public sealed class ImpersonationService
{
    private const string DeviceName = "Login as a company";

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenant;
    private readonly ITokenService _tokens;
    private readonly SessionRevoker _revoker;
    private readonly IAuditWriter _events;
    private readonly CompanyService _companies;

    public ImpersonationService(
        IAppDbContext db, IClock clock, ICurrentUser currentUser, ITenantContext tenant, ITokenService tokens, SessionRevoker revoker,
        IAuditWriter events, CompanyService companies)
    {
        _companies = companies;
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _tenant = tenant;
        _tokens = tokens;
        _revoker = revoker;
        _events = events;
    }

    public async Task<ImpersonationTokenDto> StartAsync(Guid companyId, ImpersonationStartRequest request, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(client);
        var userId = _currentUser.UserId ?? throw new ForbiddenException();
        // A deleted (and so a purged) company is "not found"; one being offboarded is refused.
        var companyName = (await _companies.FindOpenToChangeAsync(companyId, cancellationToken)).Name;
        var user = await _db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId, cancellationToken);
        var ownSessionId = _currentUser.SessionId;
        var platform = await _db.UserSessions.Where(s => s.Id == ownSessionId).Select(s => s.Platform).FirstOrDefaultAsync(cancellationToken);

        var now = _clock.UtcNow;
        var expiresAt = now + AuthOptions.ImpersonationLifetime;
        var session = UserSession.ForImpersonation(userId, companyId, DeviceName, platform, now, expiresAt, client.IpAddress, client.UserAgent);
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            _db.UserSessions.Add(session);
            await _db.SaveChangesAsync(cancellationToken);
            await _events.WriteAsync(
                new SecurityEvent(SecurityEvents.ImpersonationStart, userId, companyId) { SessionId = session.Id, Reason = request.Reason.Trim() },
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var token = _tokens.CreateImpersonation(user, session.Id, companyId, now);
        return new ImpersonationTokenDto(token.Value, token.ExpiresAt, companyId, companyName);
    }

    /// <summary>Ends the session of the impersonation token the request was made with.</summary>
    public async Task EndAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new ForbiddenException();
        var sessionId = _currentUser.SessionId ?? throw new ForbiddenException();
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _revoker.RevokeAsync(s => s.Id == sessionId, UserSession.ReasonImpersonationEnded, cancellationToken);
            await _events.WriteAsync(new SecurityEvent(SecurityEvents.ImpersonationEnd, userId, companyId) { SessionId = sessionId }, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(s => s.Id == sessionId, cancellationToken);
    }
}
