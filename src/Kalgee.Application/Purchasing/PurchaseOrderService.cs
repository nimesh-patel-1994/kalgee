using System.Data.Common;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Notifications;
using Kalgee.Application.Staff;
using Kalgee.Application.Stock;
using Kalgee.Application.Tax;
using Kalgee.Domain.Alerts;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// The commands on purchase orders (REQ-038, TS-025 steps 1 to 6, SEC-BE-023). Every change of an existing order locks its row first;
/// a submit above the PO approval value by staff waits for the Company Admin, who decides it once.
/// </summary>
public sealed class PurchaseOrderService
{
    private const string LockNotAvailable = "55P03";
    private const decimal MaxTotal = 9_999_999_999_999_999.99m;

    private readonly IAppDbContext _db;
    private readonly PurchaseOrderQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;
    private readonly INotificationService _notifications;

    public PurchaseOrderService(
        IAppDbContext db,
        PurchaseOrderQueryService queries,
        DocumentNumberService numbers,
        RequestContext request,
        IClock clock,
        IIdempotencyContext idempotency,
        INotificationService notifications)
    {
        _db = db;
        _queries = queries;
        _numbers = numbers;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
        _notifications = notifications;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    public async Task<PurchaseOrderDto> CreateAsync(PurchaseOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = await SupplierAsync(request.SupplierId, cancellationToken);
        var orderDate = request.OrderDate ?? await TodayAsync(cancellationToken);
        EnsureExpected(request.ExpectedDate, orderDate);
        var items = await LineItemsAsync(request.Lines, cancellationToken);
        await EnsureRatesAsync(request.Lines, cancellationToken);
        var sums = await TotalsAsync(request.Lines, supplier, cancellationToken);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var order = await NewOrderAsync(orderDate, null, cancellationToken);
        order.SupplierId = supplier.Id;
        order.ExpectedDate = request.ExpectedDate;
        order.Notes = request.Notes.TrimToNull();
        SetLines(order, request.Lines, items, sums);
        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(order, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Replaces a draft that is not waiting for approval.</summary>
    public async Task<PurchaseOrderDto> UpdateAsync(Guid purchaseOrderId, PurchaseOrderUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (order, lines) = await LockAsync(purchaseOrderId, cancellationToken);
        Ensure(PurchaseOrderAction.Edit, order, lines, PurchasingProblemCodes.PoNotEditable);
        RowVersion.Ensure(order, request.Version);
        var supplier = await SupplierAsync(request.SupplierId, cancellationToken);
        var orderDate = request.OrderDate ?? order.OrderDate;
        EnsureExpected(request.ExpectedDate, orderDate);
        var items = await LineItemsAsync(request.Lines, cancellationToken);
        await EnsureRatesAsync(request.Lines, cancellationToken);
        var sums = await TotalsAsync(request.Lines, supplier, cancellationToken);

        order.SupplierId = supplier.Id;
        order.OrderDate = orderDate;
        order.ExpectedDate = request.ExpectedDate;
        order.Notes = request.Notes.TrimToNull();
        _db.PurchaseOrderLines.RemoveRange(lines);
        SetLines(order, request.Lines, items, sums, add: false);
        // The order's version moves with every save, also when only the lines changed.
        _db.Entry(order).Property(o => o.GrandTotal).IsModified = true;
        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(order, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <returns>The order and the status of the answer: 200 approved, 202 waiting for the Company Admin.</returns>
    public async Task<(PurchaseOrderDto Order, int Status)> SubmitAsync(Guid purchaseOrderId, VersionOnlyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyList<EmailMessage> emails = [];
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (order, lines) = await LockAsync(purchaseOrderId, cancellationToken);
        Ensure(PurchaseOrderAction.Submit, order, lines, PurchasingProblemCodes.PoNotEditable);
        RowVersion.Ensure(order, request.Version);

        var settings = await _db.CompanySettings.AsNoTracking().Select(s => new { s.ApprovalValue, s.PoApprovalValue })
            .FirstOrDefaultAsync(cancellationToken);
        var threshold = settings?.PoApprovalValue ?? settings?.ApprovalValue ?? AdjustmentService.DefaultApprovalValue;
        var waits = order.GrandTotal > threshold && _request.RoleKind == RoleKind.Staff;
        order.RejectionNote = null;
        if (waits)
        {
            var approval = new ApprovalRequest
            {
                RequestType = ApprovalRequestType.PurchaseOrder,
                EntityId = order.Id,
                Amount = order.GrandTotal,
                RequestedBy = _request.UserId,
                RequestedAt = _clock.UtcNow,
            };
            _db.ApprovalRequests.Add(approval);
            order.Approval = PurchaseOrderApproval.Pending;
            order.ApprovalRequestId = approval.Id;
            emails = await NotifyRequestedAsync(approval, order, cancellationToken);
        }
        else
        {
            order.Status = PurchaseOrderStatus.Approved;
            order.Approval = PurchaseOrderApproval.None;
        }

        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(order, cancellationToken);
        var status = waits ? 202 : 200;
        await _idempotency.CompleteInTransactionAsync(status, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _notifications.SendEmailsAsync(emails, CancellationToken.None); // after the commit: the answer stands even if the client has gone
        return (dto, status);
    }

    public Task<PurchaseOrderDto> ApproveAsync(Guid purchaseOrderId, ApprovalDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return DecideAsync(purchaseOrderId, decision, ApprovalStatus.Approved, decision.Note.TrimToNull(), cancellationToken);
    }

    public Task<PurchaseOrderDto> RejectAsync(Guid purchaseOrderId, ApprovalDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var note = decision.Note?.Trim();
        if (note is not { Length: >= ApprovalRequest.MinNoteLength and <= ApprovalRequest.MaxNoteLength })
        {
            throw new ValidationFailedException("note", $"Give a note of {ApprovalRequest.MinNoteLength} to {ApprovalRequest.MaxNoteLength} characters.");
        }

        return DecideAsync(purchaseOrderId, decision, ApprovalStatus.Rejected, note, cancellationToken);
    }

    public async Task<PurchaseOrderDto> CancelAsync(Guid purchaseOrderId, VersionOnlyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (order, lines) = await LockAsync(purchaseOrderId, cancellationToken);
        Ensure(PurchaseOrderAction.Cancel, order, lines, PurchasingProblemCodes.PoNotCancellable);
        RowVersion.Ensure(order, request.Version);
        order.Status = PurchaseOrderStatus.Cancelled;
        order.Approval = PurchaseOrderApproval.None;
        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(order, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <returns>The draft of the alert and the status of the answer: 201 made now, 200 made before.</returns>
    public async Task<(PurchaseOrderDto Order, int Status)> CreateFromAlertAsync(Guid alertId, PurchaseOrderFromAlertRequest? request, CancellationToken cancellationToken)
    {
        var alert = await _db.Alerts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == alertId, cancellationToken) ?? throw new NotFoundException();
        if (await ExistingDraftAsync(alertId, cancellationToken) is { } existing)
        {
            return (existing, 200);
        }

        if (alert.Kind != AlertKind.LowStock || alert.ResolvedAt is not null)
        {
            throw AlertNotOpen();
        }

        var item = await _db.StockItems.AsNoTracking().FirstAsync(i => i.Id == alert.StockItemId, cancellationToken);
        var info = await StockItemNames.ReadAsync(_db, item, cancellationToken);
        var supplierId = request?.SupplierId
            ?? (item.ItemType == StockItemType.RawMaterial
                ? await _db.RawMaterials.AsNoTracking().Where(m => m.Id == item.RefId).Select(m => m.DefaultSupplierId).FirstOrDefaultAsync(cancellationToken)
                : null)
            ?? throw new BusinessRuleException(PurchasingProblemCodes.SupplierRequired, "Choose the supplier: the item has no default supplier.");
        var supplier = await SupplierAsync(supplierId, cancellationToken);

        var step = (decimal)Math.Pow(10, info.UnitDecimals);
        var quantity = Math.Ceiling((item.ReorderQty > 0 ? item.ReorderQty : item.MinStockQty - item.OnHandQty) * step) / step;
        if (quantity <= 0)
        {
            throw AlertNotOpen();
        }

        var (rate, igstRate) = await SuggestedPriceAsync(item, cancellationToken);
        IReadOnlyList<PurchaseOrderLineRequest> lines =
            [new() { StockItemId = item.Id, Quantity = quantity, Rate = rate, IgstRate = igstRate }];
        var sums = await TotalsAsync(lines, supplier, cancellationToken);
        var orderDate = await TodayAsync(cancellationToken);
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            var order = await NewOrderAsync(orderDate, alert.Id, cancellationToken);
            order.SupplierId = supplier.Id;
            SetLines(order, lines, new Dictionary<Guid, StockItem> { [item.Id] = item }, sums);
            await _db.SaveChangesAsync(cancellationToken);
            var dto = await _queries.ToDtoAsync(order, cancellationToken);
            await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (dto, 201);
        }
        catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // A second click at the same time: ux_purchase_orders_company_source_alert kept one draft, which is the answer.
            _db.ChangeTracker.Clear();
            return await ExistingDraftAsync(alertId, cancellationToken) is { } won ? (won, 200) : throw new ConflictException("conflict-version", "Try again.");
        }
    }

    private static BusinessRuleException AlertNotOpen() =>
        new(PurchasingProblemCodes.AlertNotOpen, "A draft can be made only from an open low-stock alert.");

    private static void EnsureExpected(DateOnly? expected, DateOnly orderDate)
    {
        if (expected < orderDate)
        {
            throw new ValidationFailedException("expectedDate", "The expected date cannot be before the order date.");
        }
    }

    private static void Ensure(PurchaseOrderAction action, PurchaseOrder order, IReadOnlyList<PurchaseOrderLine> lines, string code)
    {
        if (!PurchaseOrderRules.Allows(action, order.Status, order.Approval, lines.Any(l => l.ReceivedQty > 0)))
        {
            throw new BusinessRuleException(code, "The purchase order cannot be changed this way in its current state.");
        }
    }

    private Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);

    /// <summary>The draft already made from the alert (<c>ux_purchase_orders_company_source_alert</c>).</summary>
    private async Task<PurchaseOrderDto?> ExistingDraftAsync(Guid alertId, CancellationToken cancellationToken)
    {
        var order = await _db.PurchaseOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.SourceAlertId == alertId && o.Status != PurchaseOrderStatus.Cancelled, cancellationToken);
        return order is null ? null : await _queries.ToDtoAsync(order, cancellationToken);
    }

    /// <summary>
    /// The latest price of the item (<c>ix_price_history_company_item_effective</c>), else the price of its master, else 0; the GST
    /// rate is the product's for finished goods and 0 for the rest.
    /// </summary>
    private async Task<(decimal Rate, decimal IgstRate)> SuggestedPriceAsync(StockItem item, CancellationToken cancellationToken)
    {
        var latest = await _db.PriceHistory.AsNoTracking().Where(p => p.StockItemId == item.Id).OrderByDescending(p => p.EffectiveAt)
            .ThenByDescending(p => p.Id).Select(p => (decimal?)p.UnitPrice).FirstOrDefaultAsync(cancellationToken);
        decimal? master = null;
        var igstRate = 0m;
        if (item.ItemType == StockItemType.FinishedGood)
        {
            var product = await _db.Products.AsNoTracking().Where(p => p.Id == item.RefId).Select(p => new { p.CostPrice, p.TaxType, p.IgstRate })
                .FirstAsync(cancellationToken);
            master = product.CostPrice;
            igstRate = product.TaxType == TaxType.Taxable ? product.IgstRate : 0m;
        }
        else if (item.ItemType == StockItemType.RawMaterial)
        {
            master = await _db.RawMaterials.AsNoTracking().Where(m => m.Id == item.RefId).Select(m => m.StandardPrice).FirstOrDefaultAsync(cancellationToken);
        }
        else if (item.ItemType == StockItemType.Packing)
        {
            master = await _db.PackingItems.AsNoTracking().Where(p => p.Id == item.RefId).Select(p => p.Price).FirstOrDefaultAsync(cancellationToken);
        }

        return (latest ?? master ?? 0m, igstRate);
    }

    private async Task<Supplier> SupplierAsync(Guid supplierId, CancellationToken cancellationToken)
    {
        var supplier = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == supplierId, cancellationToken)
            ?? throw new NotFoundException();
        return supplier.Active ? supplier : throw new BusinessRuleException(PurchasingProblemCodes.SupplierInactive, "The supplier is inactive.");
    }

    /// <summary>The company's stock items of the lines (by primary key), one line per item, quantities within the unit's decimals.</summary>
    private async Task<Dictionary<Guid, StockItem>> LineItemsAsync(IReadOnlyList<PurchaseOrderLineRequest> lines, CancellationToken cancellationToken)
    {
        var ids = lines.Select(l => l.StockItemId).ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            throw new ValidationFailedException(PurchasingProblemCodes.DuplicateItem, "lines", "Each item can be on one line only.");
        }

        var items = await _db.StockItems.AsNoTracking().Where(i => ids.Contains(i.Id)).ToListAsync(cancellationToken);
        if (items.Count != ids.Count)
        {
            throw new NotFoundException();
        }

        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        for (var i = 0; i < lines.Count; i++)
        {
            NewHoldings.EnsureQuantity(lines[i].Quantity, infos[lines[i].StockItemId], $"lines[{i}].quantity");
        }

        return items.ToDictionary(i => i.Id);
    }

    /// <summary>Every rate is one of the company's tax system (the tax master, TS-014).</summary>
    private async Task EnsureRatesAsync(IReadOnlyList<PurchaseOrderLineRequest> lines, CancellationToken cancellationToken)
    {
        var systemId = await _db.CompanyTaxDefaults.AsNoTracking().Select(d => (Guid?)d.TaxSystemId).FirstOrDefaultAsync(cancellationToken)
            ?? await _db.TaxSystems.Where(s => s.Code == TaxSystem.IndiaGst).Select(s => s.Id).SingleAsync(cancellationToken);
        var wanted = lines.Select(l => l.IgstRate).Distinct().ToList();
        var known = await _db.TaxRates.AsNoTracking().Where(r => r.TaxSystemId == systemId && wanted.Contains(r.Rate)).Select(r => r.Rate)
            .ToListAsync(cancellationToken);
        if (wanted.Except(known).Any())
        {
            throw new BusinessRuleException(TaxProblemCodes.RateNotInTaxMaster, "The GST rate is not a rate of the tax system.");
        }
    }

    private async Task<DocumentSums> TotalsAsync(IReadOnlyList<PurchaseOrderLineRequest> lines, Supplier supplier, CancellationToken cancellationToken)
    {
        var supply = await _queries.SupplyWithAsync(supplier.StateCode, cancellationToken);
        var sums = DocumentTotals.Calculate([.. lines.Select(l => new DocumentLineInput(l.Quantity, l.Rate, l.IgstRate))], supply);
        return sums.GrandTotal <= MaxTotal ? sums : throw new ValidationFailedException("lines", "The order total is too large.");
    }

    /// <summary>A new draft with the next number of its financial year; needs the caller's transaction.</summary>
    private async Task<PurchaseOrder> NewOrderAsync(DateOnly orderDate, Guid? sourceAlertId, CancellationToken cancellationToken) => new()
    {
        Number = await _numbers.NextAsync(DocumentNumberService.PurchaseOrder, CompanyId, orderDate, _clock.UtcNow, cancellationToken),
        OrderDate = orderDate,
        SourceAlertId = sourceAlertId,
    };

    private void SetLines(
        PurchaseOrder order, IReadOnlyList<PurchaseOrderLineRequest> lines, Dictionary<Guid, StockItem> items, DocumentSums sums, bool add = true)
    {
        order.Subtotal = sums.Subtotal;
        order.TaxTotal = sums.TaxTotal;
        order.GrandTotal = sums.GrandTotal;
        if (add)
        {
            _db.PurchaseOrders.Add(order);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var line = sums.Lines[i];
            _db.PurchaseOrderLines.Add(new PurchaseOrderLine
            {
                PurchaseOrderId = order.Id,
                LineNo = (short)(i + 1),
                StockItemId = items[lines[i].StockItemId].Id,
                Quantity = lines[i].Quantity,
                Rate = lines[i].Rate,
                IgstRate = line.IgstRate,
                CgstRate = line.CgstRate,
                SgstRate = line.SgstRate,
                Taxable = line.Amounts.TaxableValue,
                TaxAmount = line.Amounts.Tax,
            });
        }
    }

    /// <summary>The document row first (<c>SELECT … FOR UPDATE</c> by primary key), then the order and its lines.</summary>
    private async Task<(PurchaseOrder Order, List<PurchaseOrderLine> Lines)> LockAsync(Guid purchaseOrderId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await _db.LockPurchaseOrderAsync(CompanyId, purchaseOrderId, cancellationToken))
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (ex.SqlState == LockNotAvailable)
        {
            throw new ConflictException(StockProblemCodes.StockBusy, "The order is being changed by another request. Try again.") { RetryAfterSeconds = 1 };
        }

        var order = await _db.PurchaseOrders.FirstAsync(o => o.Id == purchaseOrderId, cancellationToken);
        var lines = await _db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == purchaseOrderId).ToListAsync(cancellationToken);
        return (order, lines);
    }

    /// <summary>Decided once: the order row is locked, so a second decision finds nothing pending (409 before the version check).</summary>
    private async Task<PurchaseOrderDto> DecideAsync(
        Guid purchaseOrderId, ApprovalDecision decision, ApprovalStatus outcome, string? note, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (order, lines) = await LockAsync(purchaseOrderId, cancellationToken);
        var action = outcome == ApprovalStatus.Approved ? PurchaseOrderAction.Approve : PurchaseOrderAction.Reject;
        if (!PurchaseOrderRules.Allows(action, order.Status, order.Approval, lines.Any(l => l.ReceivedQty > 0)))
        {
            throw new ConflictException(StockProblemCodes.ApprovalAlreadyDecided, "This purchase order is not waiting for approval.");
        }

        RowVersion.Ensure(order, decision.Version);
        var request = await _db.ApprovalRequests.FirstAsync(r => r.Id == order.ApprovalRequestId, cancellationToken);
        request.Status = outcome;
        request.DecidedBy = _request.UserId;
        request.DecidedAt = _clock.UtcNow;
        request.ViaImpersonation = _request.ViaImpersonation;
        request.Note = note;
        if (outcome == ApprovalStatus.Approved)
        {
            order.Status = PurchaseOrderStatus.Approved;
            order.Approval = PurchaseOrderApproval.None;
        }
        else
        {
            order.Approval = PurchaseOrderApproval.Rejected;
            order.RejectionNote = note;
        }

        var emails = await NotifyDecidedAsync(request, order, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(order, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(200, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _notifications.SendEmailsAsync(emails, CancellationToken.None); // after the commit: the answer stands even if the client has gone
        return dto;
    }

    private Task<string> SupplierNameAsync(Guid supplierId, CancellationToken cancellationToken) =>
        _db.Suppliers.AsNoTracking().Where(s => s.Id == supplierId).Select(s => s.Name).FirstAsync(cancellationToken);

    /// <summary><c>approval-requested</c> to the Company Admins (SEC-BE-020), added before the save; the emails go out after the commit.</summary>
    private async Task<IReadOnlyList<EmailMessage>> NotifyRequestedAsync(ApprovalRequest approval, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var requesterId = _request.UserId;
        var requester = await _db.Users.AsNoTracking().Where(u => u.Id == requesterId).Select(u => u.FullName).FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        var admins = await _notifications.CompanyAdminsAsync(CompanyId, cancellationToken);
        var content = NotificationTemplates.PurchaseOrderApprovalRequested(
            approval.Id, order.Id, requester, order.Number, await SupplierNameAsync(order.SupplierId, cancellationToken), order.GrandTotal);
        return await _notifications.NotifyAsync(admins, content, cancellationToken);
    }

    /// <summary><c>approval-decided</c> to the requester while still active or invited in the company, else nobody (SEC-BE-020).</summary>
    private async Task<IReadOnlyList<EmailMessage>> NotifyDecidedAsync(ApprovalRequest request, PurchaseOrder order, CancellationToken cancellationToken)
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

        var content = NotificationTemplates.PurchaseOrderDecided(
            request.Id, order.Id, request.Status == ApprovalStatus.Approved, order.Number,
            await SupplierNameAsync(order.SupplierId, cancellationToken), order.GrandTotal, request.Note);
        return await _notifications.NotifyAsync(requester, content, cancellationToken);
    }
}
