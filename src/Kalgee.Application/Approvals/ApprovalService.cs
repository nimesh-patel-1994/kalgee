using System.Globalization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Notifications;
using Kalgee.Application.Stock;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Approvals;

/// <summary>
/// The approval inbox of the Company Admin (REQ-026, TS-017 MS-1.4 step 6, SEC-BE-020): a request is decided once (status checked,
/// then the <c>version</c>, then the save's <c>xmin</c>); approve posts the adjustment in the same transaction with a fresh lock and FEFO
/// run, and when the stock has gone the request and the adjustment become failed (committed) and the approver gets 422. Every decision
/// is audited with its actor and the 'login as' flag by the audit interceptor.
/// </summary>
public sealed class ApprovalService
{
    private const string Savepoint = "approval_posting";

    private readonly IAppDbContext _db;
    private readonly AdjustmentService _adjustments;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;
    private readonly INotificationService _notifications;

    public ApprovalService(
        IAppDbContext db, AdjustmentService adjustments, RequestContext request, IClock clock, IIdempotencyContext idempotency, INotificationService notifications)
    {
        _db = db;
        _adjustments = adjustments;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
        _notifications = notifications;
    }

    /// <summary>TS-017.Q6: pending first (the default), newest first.</summary>
    public async Task<ApprovalPageDto> ListAsync(int? page, int? pageSize, string? status, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        var all = status == "all";
        var wanted = all ? (ApprovalStatus?)null : ContractEnums.Parse<ApprovalStatus>(status, "status") ?? ApprovalStatus.Pending;
        // Stock requests only: the contract's inbox row always has an adjustment; purchase orders have their own list (OQ-58).
        var requests = _db.ApprovalRequests.AsNoTracking().Where(r => r.RequestType != ApprovalRequestType.PurchaseOrder);
        if (wanted is { } s)
        {
            requests = requests.Where(r => r.Status == s);
        }

        var total = await requests.LongCountAsync(cancellationToken);
        var rows = await requests.OrderBy(r => r.Status != ApprovalStatus.Pending).ThenByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .Skip(paging.Skip).Take(paging.PageSize).ToListAsync(cancellationToken);
        var pending = await _db.ApprovalRequests.CountAsync(
            r => r.Status == ApprovalStatus.Pending && r.RequestType != ApprovalRequestType.PurchaseOrder, cancellationToken);
        var result = PageResult<ApprovalRequestDto>.From(await ToDtosAsync(rows, cancellationToken), paging, total);
        return new ApprovalPageDto(result.Items, result.Page, result.PageSize, result.TotalCount, result.HasNextPage, pending);
    }

    public async Task<ApprovalRequestDto> ApproveAsync(Guid approvalId, ApprovalDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (request, adjustment) = await DecideAsync(approvalId, decision, ApprovalStatus.Approved, decision.Note?.Trim(), cancellationToken);
        await transaction.CreateSavepointAsync(Savepoint, cancellationToken);
        try
        {
            await _adjustments.ApplyAsync(adjustment, _clock.UtcNow, cancellationToken);
        }
        catch (AppException ex) when (FailureReason(ex, adjustment) is { } reason)
        {
            // The request can no longer be posted as asked (stock gone, supplier deactivated, number taken): both rows record why,
            // that is kept, and the approver's 422 is stored with the key so a retry gets the same answer.
            await transaction.RollbackToSavepointAsync(Savepoint, cancellationToken);
            foreach (var entry in _db.ChangeTracker.Entries().Where(e => e.Entity != request && e.Entity != adjustment).ToList())
            {
                entry.State = EntityState.Detached;
            }

            request.Status = ApprovalStatus.Failed;
            adjustment.Status = AdjustmentStatus.Failed;
            adjustment.FailureReason = reason;
            adjustment.DecidedAt = _clock.UtcNow;
            // Added after the rollback to the savepoint, so the failure's notification is committed with it.
            var failureEmails = await NotifyDecidedAsync(request, adjustment, reason, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            var refusal = ex is BusinessRuleException { Code: StockProblemCodes.InsufficientStock } ? ex : new BusinessRuleException(StockProblemCodes.ApprovalFailed, reason);
            await _idempotency.CompleteWithProblemInTransactionAsync(refusal, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await _notifications.SendEmailsAsync(failureEmails, CancellationToken.None); // after the commit: the answer stands even if the client has gone
            if (ReferenceEquals(refusal, ex))
            {
                throw;
            }

            throw refusal;
        }

        var emails = await NotifyDecidedAsync(request, adjustment, null, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        var dto = (await ToDtosAsync([request], cancellationToken))[0];
        await _idempotency.CompleteInTransactionAsync(200, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _notifications.SendEmailsAsync(emails, CancellationToken.None); // after the commit: the answer stands even if the client has gone
        return dto;
    }

    public async Task<ApprovalRequestDto> RejectAsync(Guid approvalId, ApprovalDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var note = decision.Note?.Trim();
        if (note is not { Length: >= ApprovalRequest.MinNoteLength and <= ApprovalRequest.MaxNoteLength })
        {
            throw new ValidationFailedException("note", $"Give a note of {ApprovalRequest.MinNoteLength} to {ApprovalRequest.MaxNoteLength} characters.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (request, adjustment) = await DecideAsync(approvalId, decision, ApprovalStatus.Rejected, note, cancellationToken);
        adjustment.Status = AdjustmentStatus.Rejected;
        adjustment.DecidedAt = request.DecidedAt;
        var emails = await NotifyDecidedAsync(request, adjustment, note, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _notifications.SendEmailsAsync(emails, CancellationToken.None); // after the commit: the answer stands even if the client has gone
        return (await ToDtosAsync([request], cancellationToken))[0];
    }

    /// <summary>
    /// The conditional update <c>pending → decided</c>: another decision first is 409 <c>approval-already-decided</c>, a stale version
    /// 409 <c>conflict-version</c>; two deciders at once meet at the <c>xmin</c> check of the save and the second gets the first answer.
    /// </summary>
    private async Task<(ApprovalRequest Request, StockAdjustment Adjustment)> DecideAsync(
        Guid approvalId, ApprovalDecision decision, ApprovalStatus outcome, string? note, CancellationToken cancellationToken)
    {
        var request = await _db.ApprovalRequests.FirstOrDefaultAsync(r => r.Id == approvalId && r.RequestType != ApprovalRequestType.PurchaseOrder, cancellationToken)
            ?? throw new NotFoundException();
        ThrowIfDecided(request);
        RowVersion.Ensure(request, decision.Version);
        request.Status = outcome;
        request.DecidedBy = _request.UserId;
        request.DecidedAt = _clock.UtcNow;
        request.ViaImpersonation = _request.ViaImpersonation;
        request.Note = string.IsNullOrEmpty(note) ? null : note;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Decided();
        }

        var adjustment = await _db.StockAdjustments.FirstAsync(a => a.Id == request.EntityId, cancellationToken);
        return (request, adjustment);
    }

    /// <summary>
    /// <c>approval-decided</c> to the requester while still active or invited in the request's company, else nobody (SEC-BE-020); added
    /// to the context before the decision's save, the returned emails go out after the commit. <paramref name="detail"/> is the
    /// rejection note or the failure reason.
    /// </summary>
    private async Task<IReadOnlyList<EmailMessage>> NotifyDecidedAsync(
        ApprovalRequest request, StockAdjustment adjustment, string? detail, CancellationToken cancellationToken)
    {
        var requesterId = request.RequestedBy;
        var companyId = request.CompanyId;
        var requester = await _db.Users.AsNoTracking()
            .Where(u => u.Id == requesterId && u.CompanyId == companyId && (u.Status == UserStatus.Active || u.Status == UserStatus.Invited))
            .ToListAsync(cancellationToken);
        if (requester.Count == 0)
        {
            return [];
        }

        var item = await _db.StockItems.AsNoTracking().FirstAsync(i => i.Id == adjustment.StockItemId, cancellationToken);
        var info = await StockItemNames.ReadAsync(_db, item, cancellationToken);
        var content = NotificationTemplates.ApprovalDecided(request.Id, adjustment.Status, AdjustmentService.Summary(adjustment, info), detail);
        return await _notifications.NotifyAsync(requester, content, cancellationToken);
    }

    /// <summary>Why an approved request cannot be posted now, or null for a failure that leaves the request pending (busy, conflict).</summary>
    private static string? FailureReason(AppException exception, StockAdjustment adjustment) => exception switch
    {
        BusinessRuleException { Code: StockProblemCodes.InsufficientStock } e => string.Create(
            CultureInfo.InvariantCulture, $"Not enough stock at approval: {e.Extensions!["available"]} available, {adjustment.Quantity} requested."),
        NotFoundException => "The batch, lot or supplier of the request is no longer available.",
        ConflictException { Code: StockProblemCodes.HoldingNumberTaken } => "The batch or lot number of the request is taken by now.",
        _ => null,
    };

    private static void ThrowIfDecided(ApprovalRequest request)
    {
        if (request.Status != ApprovalStatus.Pending)
        {
            throw Decided();
        }
    }

    private static ConflictException Decided() => new(StockProblemCodes.ApprovalAlreadyDecided, "This request has already been decided.");

    private async Task<List<ApprovalRequestDto>> ToDtosAsync(IReadOnlyList<ApprovalRequest> rows, CancellationToken cancellationToken)
    {
        var entityIds = rows.Select(r => r.EntityId).ToList();
        var adjustments = await _db.StockAdjustments.AsNoTracking().Where(a => entityIds.Contains(a.Id)).ToListAsync(cancellationToken);
        var dtos = (await AdjustmentService.ToDtosAsync(_db, adjustments, cancellationToken)).ToDictionary(a => a.Id);
        var userIds = rows.SelectMany(r => new[] { r.RequestedBy, r.DecidedBy }).Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
        // Company users only: a Super Admin acting through 'login as' shows no name (viaImpersonation says who it was).
        var names = await _db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        return [.. rows.Select(r => new ApprovalRequestDto(r.Id, r.RequestType, r.Status, r.Amount, dtos[r.EntityId], r.RequestedAt, r.ViaImpersonation, r.Version)
        {
            RequestedByName = r.RequestedBy is { } by ? names.GetValueOrDefault(by) : null,
            DecidedByName = r.DecidedBy is { } decider ? names.GetValueOrDefault(decider) : null,
            DecidedAt = r.DecidedAt,
            Note = r.Note,
        })];
    }
}
