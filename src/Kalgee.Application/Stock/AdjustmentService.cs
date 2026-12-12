using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Notifications;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>
/// Adjustments with a reason (REQ-026, TS-017 MS-1.4 steps 5 and 6): the value is worked out on the server (add: the holding's or the
/// new line's cost; reduce: the costs of a FEFO allocation without a lock). A staff member's adjustment above the company's approval
/// value waits for the Company Admin (202, stock unchanged); everything else is posted at once (201). A reduce short of stock is refused
/// at once and nothing waits.
/// </summary>
public sealed class AdjustmentService
{
    public const string SourceType = "stock-adjustment";

    /// <summary>The approval value of a company without settings (TS-017 MS-1.4 step 6).</summary>
    public const decimal DefaultApprovalValue = 5000m;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly StockPostingService _posting;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;
    private readonly INotificationService _notifications;

    public AdjustmentService(
        IAppDbContext db, StockPostingService posting, RequestContext request, IClock clock, IIdempotencyContext idempotency, INotificationService notifications)
    {
        _db = db;
        _posting = posting;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
        _notifications = notifications;
    }

    /// <returns>The adjustment and the status of the answer: 201 applied, 202 waiting for approval.</returns>
    public Task<(StockAdjustmentDto Adjustment, int Status)> CreateAsync(StockAdjustmentRequest request, CancellationToken cancellationToken) =>
        CreateAsync(request, null, cancellationToken);

    /// <summary>A wastage entry (TS-018 step 6) is the same path with its kind and reason; its note may be empty.</summary>
    internal async Task<(StockAdjustmentDto Adjustment, int Status)> CreateAsync(
        StockAdjustmentRequest request, WastageReason? wastage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == request.StockItemId, cancellationToken) ?? throw new NotFoundException();
        var info = await StockItemNames.ReadAsync(_db, item, cancellationToken);
        NewHoldings.EnsureQuantity(request.Quantity, info, "quantity");
        var (unitCost, value) = await ValueAsync(item, info, request, cancellationToken);
        var approvalValue = await _db.CompanySettings.AsNoTracking().Select(s => (decimal?)s.ApprovalValue).FirstOrDefaultAsync(cancellationToken)
            ?? DefaultApprovalValue;
        var waits = value > approvalValue && _request.RoleKind == RoleKind.Staff;
        var now = _clock.UtcNow;
        var adjustment = new StockAdjustment
        {
            Kind = wastage is null ? AdjustmentKind.Adjustment : AdjustmentKind.Wastage,
            WastageReason = wastage,
            StockItemId = item.Id,
            Direction = request.Direction,
            Quantity = request.Quantity,
            UnitCost = unitCost,
            Value = value,
            Reason = request.Reason.Trim(),
            HoldingId = request.Direction == AdjustmentDirection.Add ? request.HoldingId : null,
            PinnedHoldingId = request.Direction == AdjustmentDirection.Reduce ? request.HoldingId : null,
            NewHolding = request.NewHolding is null ? null : JsonSerializer.Serialize(request.NewHolding, Json),
            Status = waits ? AdjustmentStatus.PendingApproval : AdjustmentStatus.Applied,
        };

        IReadOnlyList<EmailMessage> emails = [];
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        _db.StockAdjustments.Add(adjustment);
        if (waits)
        {
            var approval = new ApprovalRequest
            {
                RequestType = wastage is null ? ApprovalRequestType.StockAdjustment : ApprovalRequestType.StockWastage,
                EntityId = adjustment.Id,
                Amount = value,
                RequestedBy = _request.UserId,
                RequestedAt = now,
            };
            _db.ApprovalRequests.Add(approval);
            adjustment.ApprovalRequestId = approval.Id;
            emails = await NotifyRequestedAsync(approval, adjustment, info, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await ApplyAsync(adjustment, now, cancellationToken);
        }

        var dto = (await ToDtosAsync(_db, [adjustment], cancellationToken))[0];
        var status = waits ? 202 : 201;
        await _idempotency.CompleteInTransactionAsync(status, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _notifications.SendEmailsAsync(emails, CancellationToken.None); // after the commit: the answer stands even if the client has gone
        return (dto, status);
    }

    public async Task<PageResult<StockAdjustmentDto>> ListAsync(StockAdjustmentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var status = ContractEnums.Parse<AdjustmentStatus>(query.Status, "status");
        var kind = ContractEnums.Parse<AdjustmentKind>(query.Kind, "kind");
        var rows = _db.StockAdjustments.AsNoTracking();
        if (status is { } s)
        {
            rows = rows.Where(a => a.Status == s);
        }

        if (kind is { } k)
        {
            rows = rows.Where(a => a.Kind == k);
        }

        if (query.StockItemId is { } itemId)
        {
            rows = rows.Where(a => a.StockItemId == itemId);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var adjustments = await rows.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return PageResult<StockAdjustmentDto>.From(await ToDtosAsync(_db, adjustments, cancellationToken), page, total);
    }

    /// <summary>
    /// Posts an adjustment under the item lock with a fresh FEFO run (a pinned holding stays pinned) and marks it applied. Throws
    /// 422 <c>insufficient-stock</c> before anything is written when the stock is short now.
    /// </summary>
    internal async Task ApplyAsync(StockAdjustment adjustment, DateTimeOffset now, CancellationToken cancellationToken)
    {
        StockLine line;
        if (adjustment.Direction == AdjustmentDirection.Reduce)
        {
            line = new IssueLine(adjustment.StockItemId, adjustment.Quantity, adjustment.PinnedHoldingId);
        }
        else if (adjustment.NewHolding is { } json)
        {
            var item = await _db.StockItems.AsNoTracking().FirstAsync(i => i.Id == adjustment.StockItemId, cancellationToken);
            var input = JsonSerializer.Deserialize<HoldingInput>(json, Json)!;
            line = new ReceiveLine(item.Id, await NewHoldings.ResolveAsync(_db, item, await StockItemNames.ReadAsync(_db, item, cancellationToken), input, "newHolding", cancellationToken));
        }
        else
        {
            line = new IncreaseLine(adjustment.StockItemId, adjustment.HoldingId!.Value, adjustment.Quantity);
        }

        var posted = await _posting.PostAsync(
            new StockPostingRequest(adjustment.Kind == AdjustmentKind.Wastage ? MovementSource.Wastage : MovementSource.Adjustment, [line])
            {
                Reason = adjustment.Reason.TrimToNull(),
                SourceType = SourceType,
                SourceId = adjustment.Id,
            },
            cancellationToken);
        if (adjustment.Direction == AdjustmentDirection.Add)
        {
            adjustment.HoldingId = posted.Movements[0].HoldingId;
        }

        adjustment.Status = AdjustmentStatus.Applied;
        adjustment.DecidedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>What the approval notifications say about an adjustment (TS-017 MS-1.4 step 6a).</summary>
    internal static AdjustmentSummary Summary(StockAdjustment adjustment, StockItemInfo info) =>
        new(adjustment.Direction, adjustment.Quantity, info.UnitCode, info.Name, adjustment.Value);

    /// <summary>The contract shape of adjustments, with item names and who asked, one query per table.</summary>
    internal static async Task<List<StockAdjustmentDto>> ToDtosAsync(IAppDbContext db, IReadOnlyList<StockAdjustment> adjustments, CancellationToken cancellationToken)
    {
        var itemIds = adjustments.Select(a => a.StockItemId).Distinct().ToList();
        var items = await db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(db, items, cancellationToken);
        var types = items.ToDictionary(i => i.Id, i => i.ItemType);
        var userIds = adjustments.Where(a => a.CreatedBy != null).Select(a => a.CreatedBy!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        return [.. adjustments.Select(a => new StockAdjustmentDto(
            a.Id, a.Kind, a.StockItemId, types[a.StockItemId], infos[a.StockItemId].Name, infos[a.StockItemId].UnitCode, a.Direction, a.Quantity, a.Value,
            a.Status, a.CreatedAt, a.Version)
        {
            Reason = a.Reason.TrimToNull(),
            WastageReason = a.WastageReason,
            HoldingId = a.HoldingId ?? a.PinnedHoldingId,
            ApprovalRequestId = a.ApprovalRequestId,
            FailureReason = a.FailureReason,
            RequestedByName = a.CreatedBy is { } id ? names.GetValueOrDefault(id) : null,
            DecidedAt = a.DecidedAt,
        })];
    }

    /// <summary>
    /// <c>approval-requested</c> to the active or invited Company Admins of the caller's company (SEC-BE-020), added to the context
    /// before the request's save; the returned emails go out after the commit.
    /// </summary>
    private async Task<IReadOnlyList<EmailMessage>> NotifyRequestedAsync(
        ApprovalRequest approval, StockAdjustment adjustment, StockItemInfo info, CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var requesterId = _request.UserId;
        var requester = await _db.Users.AsNoTracking().Where(u => u.Id == requesterId).Select(u => u.FullName).FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        var admins = await _notifications.CompanyAdminsAsync(companyId, cancellationToken);
        return await _notifications.NotifyAsync(admins, NotificationTemplates.ApprovalRequested(approval.Id, requester, Summary(adjustment, info)), cancellationToken);
    }

    /// <summary>The cost per unit (add) and the value to compare with the approval value, in paise.</summary>
    private async Task<(decimal? UnitCost, decimal Value)> ValueAsync(StockItem item, StockItemInfo info, StockAdjustmentRequest request, CancellationToken cancellationToken)
    {
        if (request.Direction == AdjustmentDirection.Add)
        {
            decimal cost;
            if (request.NewHolding is { } input)
            {
                // Checked now, so a request that waits for approval is one that can be posted.
                cost = (await NewHoldings.ResolveAsync(_db, item, info, input, "newHolding", cancellationToken)).UnitCost;
            }
            else
            {
                cost = (await StockPostingService.FindHoldingAsync(_db, item, request.HoldingId!.Value, tracked: false, cancellationToken) ?? throw new NotFoundException()).UnitCost;
            }

            return (cost, decimal.Round(request.Quantity * cost, 2));
        }

        if (request.HoldingId is { } pinned && await StockPostingService.FindHoldingAsync(_db, item, pinned, tracked: false, cancellationToken) is null)
        {
            throw new NotFoundException();
        }

        var held = await StockPostingService.AvailableHoldingsAsync(_db, item, tracked: false, cancellationToken);
        var allocation = FefoAllocator.Allocate(held.Select(h => h.ToFefo()), request.Quantity, request.HoldingId);
        if (!allocation.Sufficient)
        {
            throw StockPostingService.Insufficient(info, allocation.Available, request.Quantity);
        }

        var costs = held.ToDictionary(h => h.Id, h => h.UnitCost);
        return (null, decimal.Round(allocation.Lines.Sum(l => l.Quantity * costs[l.HoldingId]), 2));
    }
}
