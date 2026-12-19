using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Api.Authorization;
using Kalgee.Application.Alerts;
using Kalgee.Domain.Access;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Usage;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.CrossTenant;

/// <summary>
/// BE-T-073 (TS-007 step 1, AC WB-1.1.5 #2): company A, signed in as its Admin and as a Super Admin 'logged in as' it, asks for the
/// records of company B on every route that takes an id. Routes are read from the running API, so a new one is checked by itself and
/// fails here until the suite knows which record of B its parameter names; only <see cref="CrossTenantExemptAttribute"/> leaves a
/// route out. Ids in queries and bodies are read from the generated OpenAPI document and need a case in the same way. Every request
/// is repeated by someone who may make it, which proves that the ids and bodies are real and the refusal is about the tenant.
/// </summary>
public sealed class CrossTenantSuite : CompanyTestBase
{
    /// <summary>The test-only tenant table; it has no endpoint of the product.</summary>
    private const string TestTable = "widgets";

    /// <summary>Seeded platform data with more rows than one page; no company writes to it.</summary>
    private const string SeededList = "/v1/tax/hsn-codes";

    /// <summary>The suite calls every route in a row; the fair use limit of a company has its own tests.</summary>
    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["CompanyRateLimit:Burst"] = "10000";
    }

    /// <summary>The record each route parameter names, keyed by the route up to that parameter.</summary>
    private static readonly Dictionary<string, Func<Records, Guid>> RouteIds = new()
    {
        ["/v1/auth/sessions/{sessionId}"] = r => r.SessionId,
        ["/v1/brands/{brandId}"] = r => r.BrandId,
        ["/v1/categories/{categoryId}"] = r => r.OwnCategoryId,
        ["/v1/company/subscription/invoices/{invoiceId}"] = r => r.InvoiceId,
        ["/v1/files/{fileId}"] = r => r.FileId,
        ["/v1/goods-receipts/{goodsReceiptId}"] = r => r.GoodsReceiptId,
        ["/v1/import-jobs/{jobId}"] = r => r.ImportJobId,
        ["/v1/import-jobs/{jobId}/rows/{rowId}"] = r => r.ImportRowId,
        ["/v1/products/{productId}"] = r => r.ProductId,
        ["/v1/notifications/{notificationId}"] = r => r.NotificationId,
        ["/v1/platform/admin-roles/{roleId}"] = r => r.AdminRoleId,
        ["/v1/platform/announcements/{announcementId}"] = r => r.AnnouncementId,
        ["/v1/platform/companies/{companyId}"] = r => r.CompanyId,
        ["/v1/platform/global-categories/{categoryId}"] = r => r.CategoryId,
        ["/v1/platform/offboarding-requests/{requestId}"] = r => r.OffboardingId,
        ["/v1/platform/plans/{planId}"] = r => r.PlanId,
        ["/v1/platform/subscription-invoices/{invoiceId}"] = r => r.InvoiceId,
        ["/v1/roles/{roleId}"] = r => r.RoleId,
        ["/v1/staff/{userId}"] = r => r.StaffId,
        ["/v1/suppliers/{supplierId}"] = r => r.SupplierId,
        ["/v1/customers/{customerId}"] = r => r.CustomerId,
        ["/v1/sales/products/{itemId}"] = r => r.StockItemId,
        ["/v1/sales-invoices/{salesInvoiceId}"] = r => r.SalesInvoiceId,
        ["/v1/customer-receipts/{customerReceiptId}"] = r => r.CustomerReceiptId,
        ["/v1/credit-notes/{creditNoteId}"] = r => r.CreditNoteId,
        ["/v1/delivery-challans/{deliveryChallanId}"] = r => r.DeliveryChallanId,
        ["/v1/sales-invoices/{salesInvoiceId}/share-links/{shareLinkId}"] = r => r.ShareLinkId,
        ["/v1/unit-conversions/{conversionId}"] = r => r.ConversionId,
        ["/v1/units/{unitId}"] = r => r.UnitId,
        ["/v1/stock/items/{stockItemId}"] = r => r.StockItemId,
        ["/v1/approvals/{approvalId}"] = r => r.ApprovalId,
        ["/v1/raw-materials/{rawMaterialId}"] = r => r.RawMaterialId,
        ["/v1/packing-items/{packingItemId}"] = r => r.PackingItemId,
        ["/v1/labels/{labelId}"] = r => r.LabelId,
        ["/v1/alerts/{alertId}"] = r => r.AlertId,
        ["/v1/purchase-orders/{purchaseOrderId}"] = r => r.PurchaseOrderId,
        ["/v1/purchase-bills/{purchaseBillId}"] = r => r.PurchaseBillId,
        ["/v1/debit-notes/{debitNoteId}"] = r => r.DebitNoteId,
        ["/v1/supplier-payments/{supplierPaymentId}"] = r => r.SupplierPaymentId,
    };

    /// <summary>A query a route needs besides its ids, so that the refusal cannot be a binding error.</summary>
    private static readonly Dictionary<string, string> RouteQueries = new()
    {
        ["GET /v1/stock/items/{stockItemId}/allocation-preview"] = "?quantity=1",
    };

    /// <summary>A valid body for every id route that reads one, so that the refusal cannot be a validation error.</summary>
    private static readonly Dictionary<string, Func<Records, object>> RouteBodies = new()
    {
        ["PATCH /v1/import-jobs/{jobId}/rows/{rowId}"] = _ => new { values = new { }, version = 0 },
        ["PUT /v1/purchase-orders/{purchaseOrderId}"] = r => new { supplierId = r.SupplierId, lines = new[] { new { stockItemId = r.LotItemId, quantity = 1, rate = 1, igstRate = 0 } }, version = 0 },
        ["POST /v1/goods-receipts/{goodsReceiptId}/photos"] = r => new { fileIds = new[] { r.ReceiptPhotoFileId } },
        ["PUT /v1/purchase-bills/{purchaseBillId}/attachment"] = r => new { fileId = r.BillFileId, version = 0 },
        ["POST /v1/customer-receipts/{customerReceiptId}/allocations"] = r => new { allocations = new[] { new { salesInvoiceId = r.OpenInvoiceId, amount = 1 } } },
        ["POST /v1/delivery-challans/{deliveryChallanId}/returns"] = r => new { lines = new[] { new { deliveryChallanLineId = r.DeliveryChallanLineId, quantity = 1 } } },
        ["POST /v1/supplier-payments/{supplierPaymentId}/allocations"] = r => new { allocations = new[] { new { purchaseBillId = r.PurchaseBillId, amount = 1 } } },
        ["POST /v1/purchase-orders/{purchaseOrderId}/submit"] = _ => new { version = 0 },
        ["POST /v1/purchase-orders/{purchaseOrderId}/approve"] = _ => new { version = 0 },
        ["POST /v1/purchase-orders/{purchaseOrderId}/reject"] = _ => new { version = 0, note = "Cross-tenant check" },
        ["POST /v1/purchase-orders/{purchaseOrderId}/cancel"] = _ => new { version = 0 },
        ["POST /v1/import-jobs/{jobId}/confirm"] = _ => new { version = 0 },
        ["PATCH /v1/platform/companies/{companyId}"] = _ => new { version = 0, name = "Renamed Company" },
        ["PATCH /v1/platform/companies/{companyId}/admin"] = _ => new { version = 0, fullName = "Renamed Admin" },
        ["PATCH /v1/staff/{userId}"] = _ => new { version = 0, fullName = "Renamed Staff" },
        ["POST /v1/platform/companies/{companyId}/admin"] = r => new { fullName = "Second Admin", email = NewEmail(), adminRoleId = r.AdminRoleId },
        ["POST /v1/platform/companies/{companyId}/impersonation"] = _ => new { reason = "Support call about stock" },
        // The wrong name on purpose: the request reaches the company and offboards nothing.
        ["POST /v1/platform/companies/{companyId}/offboarding"] = _ => new { confirmName = "Not its name", reason = "The customer is leaving" },
        ["POST /v1/platform/companies/{companyId}/status"] = _ => new { action = "suspend", reason = "Payment follow-up" },
        ["POST /v1/platform/companies/{companyId}/subscription/actions"] = _ => new { action = "renew", reason = "Paid for the next period" },
        ["POST /v1/platform/plans/{planId}/archive"] = _ => new { version = 0 },
        ["PUT /v1/platform/plans/{planId}"] = r => PlanBody($"Renamed {r.PlanId:N}", version: 0),
        ["POST /v1/platform/subscription-invoices/{invoiceId}/payments"] = _ => new { method = "cash", reference = "R-1", paidOn = "2026-01-05", amount = 1 },
        ["POST /v1/staff/{userId}/activate"] = _ => new { version = 0 },
        ["POST /v1/staff/{userId}/deactivate"] = _ => new { version = 0 },
        ["PUT /v1/platform/announcements/{announcementId}"] = _ => new { kind = "announcement", title = "Renamed", body = "Dummy text.", startsAt = "2026-01-05T00:00:00Z", version = 0 },
        ["PUT /v1/platform/global-categories/{categoryId}"] = r => new { name = $"Renamed {r.CategoryId:N}", profileCode = "other", version = 0 },
        ["PUT /v1/platform/admin-roles/{roleId}"] = _ => new { name = "Renamed admin role", permissions = EveryPermission(), version = 0 },
        ["PUT /v1/roles/{roleId}"] = _ => new { name = "Renamed role", permissions = Permissions("staff:view"), version = 0 },
        ["PUT /v1/units/{unitId}"] = _ => new { code = "ren", name = "Renamed unit", decimals = 0, version = 0 },
        ["PUT /v1/brands/{brandId}"] = _ => new { name = "Renamed brand", version = 0 },
        ["PUT /v1/categories/{categoryId}"] = _ => new { name = "Renamed category", profileCode = "other", version = 0 },
        ["PUT /v1/customers/{customerId}"] = _ => new { name = "Renamed customer", stateCode = "24", active = true, version = 0 },
        ["POST /v1/sales-invoices/{salesInvoiceId}/cancel"] = _ => new { reason = "Cross-tenant check", version = 0 },
        ["POST /v1/sales-invoices/{salesInvoiceId}/share-links"] = _ => new { channel = "link" },
        ["POST /v1/sales-invoices/{salesInvoiceId}/email"] = _ => new { to = "buyer@example.test" },
        ["PUT /v1/suppliers/{supplierId}"] = _ => new { name = "Renamed supplier", stateCode = "24", version = 0 },
        ["PUT /v1/products/{productId}"] = r => new { name = "Renamed product", sku = $"REN-{r.ProductId:N}", categoryId = r.OwnCategoryId, unitId = r.BaseUnitId, mrp = 100, sellingPrice = 95, hsnCode = "2106", taxType = "exempt", taxOnDefault = false, version = 0 },
        ["PUT /v1/products/{productId}/images"] = _ => new { fileIds = Array.Empty<Guid>(), version = 0 },
        ["PUT /v1/raw-materials/{rawMaterialId}"] = r => new { code = "RENAMED", name = "Renamed material", unitId = r.BaseUnitId, version = 0 },
        ["PUT /v1/packing-items/{packingItemId}"] = r => new { name = "Renamed packing", kind = "box", unitId = r.BaseUnitId, version = 0 },
        ["PUT /v1/labels/{labelId}"] = r => new { name = "Renamed label", productId = r.ProductId, size = "2 kg", language = "English", unitId = r.BaseUnitId, version = 0 },
        ["PUT /v1/stock/items/{stockItemId}/thresholds"] = _ => new { minStockQty = 1, reorderQty = 1, version = 0 },
        ["POST /v1/approvals/{approvalId}/approve"] = _ => new { version = 0 },
        ["POST /v1/approvals/{approvalId}/reject"] = _ => new { version = 0, note = "Checked by the cross-tenant suite" },
    };

    /// <summary>Every id a query or a body takes: what company A is answered when it sends the one of company B.</summary>
    private static readonly Dictionary<string, ForeignId> ForeignIds = new()
    {
        // Filters: the id of another company matches nothing.
        ["GET /v1/staff query:roleId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/staff?roleId={other.RoleId}"))),
        ["GET /v1/audit-log query:entityId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/audit-log?entityId={other.RoleId}"))),
        ["GET /v1/audit-log query:actorUserId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/audit-log?actorUserId={other.AdminId}"))),

        ["GET /v1/platform/subscription-invoices query:companyId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
            Task.FromResult(Get($"/v1/platform/subscription-invoices?companyId={other.CompanyId}"))),
        // A period that has no invoice yet: the control reaches the company.
        ["POST /v1/platform/subscription-invoices body:companyId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/platform/subscription-invoices", new { companyId = other.CompanyId, periodStart = "2026-11-20" }))),

        // Platform routes whose ids name no tenant record: refused to every company user all the same.
        ["GET /v1/platform/audit-log query:companyId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
            Task.FromResult(Get($"/v1/platform/audit-log?companyId={other.CompanyId}"))),
        ["GET /v1/platform/audit-log query:actorUserId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
            Task.FromResult(Get($"/v1/platform/audit-log?actorUserId={other.AdminId}"))),
        ["GET /v1/platform/global-categories query:parentId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
            Task.FromResult(Get($"/v1/platform/global-categories?parentId={other.CategoryId}"))),
        ["POST /v1/platform/global-categories body:parentId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/platform/global-categories", new { name = "Child category", profileCode = "other", parentId = other.CategoryId }))),
        ["PUT /v1/platform/global-categories/{categoryId} body:parentId"] = new(HttpStatusCode.Forbidden, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Put, $"/v1/platform/global-categories/{own.CategoryId}", new { name = "Moved category", profileCode = "other", parentId = other.CategoryId, version = 0 }))),

        // References: another company's record is "not found".
        ["POST /v1/staff body:roleIds"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/staff", new { fullName = "New Staff", email = NewEmail(), roleIds = new[] { other.RoleId } }))),
        ["POST /v1/staff body:photoFileId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/staff", new { fullName = "New Staff", email = NewEmail(), roleIds = new[] { own.RoleId }, photoFileId = other.FileId }))),
        ["PATCH /v1/staff/{userId} body:roleIds"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Patch, $"/v1/staff/{own.StaffId}", new { version = await VersionAsync(caller, $"/v1/staff/{own.StaffId}"), roleIds = new[] { other.RoleId } })),
        ["PATCH /v1/staff/{userId} body:photoFileId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Patch, $"/v1/staff/{own.StaffId}", new { version = await VersionAsync(caller, $"/v1/staff/{own.StaffId}"), photoFileId = other.FileId })),
        // The contract of PATCH /v1/me has no 404: a photo that is not one's own is a field error, the same as for an unknown id.
        ["PATCH /v1/me body:photoFileId"] = new(HttpStatusCode.BadRequest, async (caller, _, other) =>
            Send(HttpMethod.Patch, "/v1/me", new { version = await VersionAsync(caller, "/v1/me"), photoFileId = other.FileId }))
        {
            RefusedWhenActingAs = true,
        },

        ["GET /v1/units/convert query:fromUnitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Get($"/v1/units/convert?quantity=1&fromUnitId={other.UnitId}&toUnitId={own.BaseUnitId}"))),
        ["GET /v1/units/convert query:toUnitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Get($"/v1/units/convert?quantity=1&fromUnitId={own.UnitId}&toUnitId={other.BaseUnitId}"))),
        ["POST /v1/unit-conversions body:fromUnitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/unit-conversions", new { fromUnitId = other.UnitId, toUnitId = own.BaseUnitId, factor = 2 }))),
        ["POST /v1/unit-conversions body:toUnitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/unit-conversions", new { fromUnitId = own.UnitId, toUnitId = other.BaseUnitId, factor = 2 }))),
        ["GET /v1/categories query:parentId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/categories?parentId={other.OwnCategoryId}"))),
        // The contract of the category writes has no 404: a parent that is neither one's own nor global is refused as a parent.
        ["POST /v1/categories body:parentId"] = new(HttpStatusCode.UnprocessableEntity, (_, _, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/categories", new { name = "Child category", profileCode = "other", parentId = other.OwnCategoryId }))),
        ["PUT /v1/categories/{categoryId} body:parentId"] = new(HttpStatusCode.UnprocessableEntity, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/categories/{own.SubCategoryId}", new { name = "Moved category", profileCode = "other", parentId = other.OwnCategoryId, version = await CategoryVersionAsync(caller, own.SubCategoryId) })),

        // Products: the records a product names are the company's own; a global category belongs to the platform and is open to every company.
        ["GET /v1/products query:categoryId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/products?categoryId={other.OwnCategoryId}"))),
        ["POST /v1/products body:categoryId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/products", ProductBody(own, categoryId: other.OwnCategoryId)))),
        ["POST /v1/products body:globalCategoryId"] = new(HttpStatusCode.Created, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/products", ProductBody(own, globalCategoryId: other.CategoryId)))),
        ["POST /v1/products body:brandId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/products", ProductBody(own, brandId: other.BrandId)))),
        ["POST /v1/products body:unitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/products", ProductBody(own, unitId: other.UnitId)))),
        ["PUT /v1/products/{productId} body:categoryId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            await ProductUpdateAsync(caller, own, categoryId: other.OwnCategoryId)),
        ["PUT /v1/products/{productId} body:globalCategoryId"] = new(HttpStatusCode.OK, async (caller, own, other) =>
            await ProductUpdateAsync(caller, own, globalCategoryId: other.CategoryId)),
        ["PUT /v1/products/{productId} body:brandId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            await ProductUpdateAsync(caller, own, brandId: other.BrandId)),
        ["PUT /v1/products/{productId} body:unitId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            await ProductUpdateAsync(caller, own, unitId: other.UnitId)),
        ["POST /v1/barcode-labels/pdf body:items.productId"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/barcode-labels/pdf", new { items = new[] { new { productId = other.ProductId, count = 1 } } }))),
        ["PUT /v1/products/{productId}/images body:fileIds"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/products/{own.ProductId}/images", new { fileIds = new[] { other.ProductImageFileId }, version = await VersionAsync(caller, $"/v1/products/{own.ProductId}") })),
        // Only the Company Admin applies the default; a 'login as' token is refused before the ids are read.
        ["POST /v1/company/tax-defaults/apply-to-products body:productIds"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/company/tax-defaults/apply-to-products", new { productIds = new[] { other.ProductId } })))
        {
            RefusedWhenActingAs = true,
        },

        // Stock (WB-1.4.2): items, holdings and suppliers are the company's own; a filter by another company's item matches nothing.
        ["GET /v1/stock/items/{stockItemId}/allocation-preview query:holdingId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Get($"/v1/stock/items/{own.StockItemId}/allocation-preview?quantity=1&holdingId={other.BatchId}"))),
        ["GET /v1/stock/adjustments query:stockItemId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/stock/adjustments?stockItemId={other.StockItemId}"))),
        ["POST /v1/stock/opening body:stockItemId"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Posting("/v1/stock/opening", new { stockItemId = other.StockItemId, lines = new[] { new { quantity = 1, unitCost = 1, expiryDate = "2030-12-31" } } }))),
        ["POST /v1/stock/opening body:lines.supplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/opening", new { stockItemId = own.LotItemId, lines = new[] { new { quantity = 1, unitCost = 1, supplierId = other.SupplierId } } }))),
        ["POST /v1/stock/adjustments body:stockItemId"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Posting("/v1/stock/adjustments", new { stockItemId = other.StockItemId, direction = "add", quantity = 1, reason = "Cross-tenant check", holdingId = other.BatchId }))),
        ["POST /v1/stock/adjustments body:holdingId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/adjustments", new { stockItemId = own.StockItemId, direction = "add", quantity = 1, reason = "Cross-tenant check", holdingId = other.BatchId }))),
        ["POST /v1/stock/adjustments body:newHolding.supplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/adjustments", new { stockItemId = own.LotItemId, direction = "add", quantity = 1, reason = "Cross-tenant check", newHolding = new { quantity = 1, unitCost = 1, supplierId = other.SupplierId } }))),

        // The contract of the profile has no 404: a logo that is not the company's own is a field error.
        ["PATCH /v1/company/profile body:logoFileId"] = new(HttpStatusCode.BadRequest, async (caller, _, other) =>
            Send(HttpMethod.Patch, "/v1/company/profile", new { version = await VersionAsync(caller, "/v1/company/profile"), logoFileId = other.LogoFileId })),

        // Platform routes: refused to every company user before the id is read.
        ["POST /v1/platform/companies body:logoFileId"] = new(HttpStatusCode.Forbidden, (_, _, other) =>
        {
            var body = CompanyBody("Epsilon Works", "EPSIL0005E");
            body["logoFileId"] = other.LogoFileId;
            return Task.FromResult(Send(HttpMethod.Post, Platform, body));
        }),
        ["PATCH /v1/platform/companies/{companyId} body:logoFileId"] = new(HttpStatusCode.Forbidden, async (caller, own, other) =>
            Send(HttpMethod.Patch, $"{Platform}/{own.CompanyId}", new { version = await VersionAsync(caller, $"{Platform}/{own.CompanyId}"), logoFileId = other.LogoFileId })),
        ["POST /v1/platform/companies/{companyId}/admin body:adminRoleId"] = new(HttpStatusCode.Forbidden, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, $"{Platform}/{own.CompanyId}/admin", new { fullName = "Second Admin", email = NewEmail(), adminRoleId = other.AdminRoleId }))),
        ["PATCH /v1/platform/companies/{companyId}/admin body:adminRoleId"] = new(HttpStatusCode.Forbidden, async (caller, own, other) =>
            Send(HttpMethod.Patch, $"{Platform}/{own.CompanyId}/admin", new { version = await VersionAsync(caller, $"{Platform}/{own.CompanyId}/admin"), adminRoleId = other.AdminRoleId })),
        ["POST /v1/platform/companies/{companyId}/subscription/actions body:planId"] = new(HttpStatusCode.Forbidden, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, $"{Platform}/{own.CompanyId}/subscription/actions", new { action = "assign", reason = "New plan", planId = other.PlanId, cycle = "monthly" }))),

        // Stock masters, stock-in and wastage (WB-1.4.3).
        ["POST /v1/raw-materials body:unitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/raw-materials", MaterialBody(own, unitId: other.UnitId)))),
        ["PUT /v1/raw-materials/{rawMaterialId} body:unitId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/raw-materials/{own.RawMaterialId}", MaterialBody(own, unitId: other.UnitId, version: await ListedVersionAsync(caller, "/v1/raw-materials", own.RawMaterialId)))),
        ["POST /v1/raw-materials body:categoryId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/raw-materials", MaterialBody(own, categoryId: other.OwnCategoryId)))),
        ["PUT /v1/raw-materials/{rawMaterialId} body:categoryId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/raw-materials/{own.RawMaterialId}", MaterialBody(own, categoryId: other.OwnCategoryId, version: await ListedVersionAsync(caller, "/v1/raw-materials", own.RawMaterialId)))),
        ["GET /v1/purchase-orders query:supplierId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/purchase-orders?supplierId={other.SupplierId}"))),
        ["PUT /v1/purchase-orders/{purchaseOrderId} body:supplierId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/purchase-orders/{own.PurchaseOrderId}", new { supplierId = other.SupplierId, lines = new[] { new { stockItemId = own.LotItemId, quantity = 1, rate = 1, igstRate = 0 } }, version = await ListedVersionAsync(caller, "/v1/purchase-orders", own.PurchaseOrderId) })),
        ["PUT /v1/purchase-orders/{purchaseOrderId} body:lines.stockItemId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/purchase-orders/{own.PurchaseOrderId}", new { supplierId = own.SupplierId, lines = new[] { new { stockItemId = other.LotItemId, quantity = 1, rate = 1, igstRate = 0 } }, version = await ListedVersionAsync(caller, "/v1/purchase-orders", own.PurchaseOrderId) })),
        // The supplier is refused before the alert's stock is looked at only when the alert can become a draft.
        ["POST /v1/alerts/{alertId}/purchase-order body:supplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting($"/v1/alerts/{own.LowStockAlertId}/purchase-order", new { supplierId = other.SupplierId }))),
        ["POST /v1/purchase-orders body:supplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-orders", new { supplierId = other.SupplierId, lines = new[] { new { stockItemId = own.LotItemId, quantity = 1, rate = 1, igstRate = 0 } } }))),
        ["POST /v1/purchase-orders body:lines.stockItemId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-orders", new { supplierId = own.SupplierId, lines = new[] { new { stockItemId = other.LotItemId, quantity = 1, rate = 1, igstRate = 0 } } }))),
        ["GET /v1/goods-receipts query:purchaseOrderId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/goods-receipts?purchaseOrderId={other.ReceivedOrderId}"))),
        ["GET /v1/goods-receipts query:supplierId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/goods-receipts?supplierId={other.SupplierId}"))),
        ["POST /v1/goods-receipts body:purchaseOrderId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/goods-receipts", ReceiptBody(other.ReceivedOrderId, own.ReceivedOrderLineId)))),
        ["POST /v1/goods-receipts body:lines.purchaseOrderLineId"] = new(HttpStatusCode.BadRequest, (_, own, other) =>
            Task.FromResult(Posting("/v1/goods-receipts", ReceiptBody(own.ReceivedOrderId, other.ReceivedOrderLineId)))),
        ["POST /v1/goods-receipts body:photoFileIds"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/goods-receipts", ReceiptBody(own.ReceivedOrderId, own.ReceivedOrderLineId, other.SparePhotoFileId)))),
        ["POST /v1/goods-receipts/{goodsReceiptId}/photos body:fileIds"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, $"/v1/goods-receipts/{own.GoodsReceiptId}/photos", new { fileIds = new[] { other.ReceiptPhotoFileId } }))),
        ["GET /v1/purchase-bills query:supplierId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/purchase-bills?supplierId={other.SupplierId}"))),
        ["POST /v1/purchase-bills body:supplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-bills", BillBody(other.SupplierId, new { stockItemId = own.LotItemId, quantity = 1, rate = 1, igstRate = 0 })))),
        ["POST /v1/purchase-bills body:lines.stockItemId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-bills", BillBody(own.SupplierId, new { stockItemId = other.LotItemId, quantity = 1, rate = 1, igstRate = 0 })))),
        ["POST /v1/purchase-bills body:goodsReceiptId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-bills", BillBody(own.SupplierId, ReceiptBillLine(own.GoodsReceiptLineId), other.GoodsReceiptId)))),
        ["POST /v1/purchase-bills body:lines.goodsReceiptLineId"] = new(HttpStatusCode.BadRequest, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-bills", BillBody(own.SupplierId, ReceiptBillLine(other.GoodsReceiptLineId), own.GoodsReceiptId)))),
        ["POST /v1/purchase-bills body:attachmentFileId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/purchase-bills", BillBody(own.SupplierId, new { stockItemId = own.LotItemId, quantity = 1, rate = 1, igstRate = 0 }, attachmentFileId: other.SpareBillFileId)))),
        ["PUT /v1/purchase-bills/{purchaseBillId}/attachment body:fileId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Put, $"/v1/purchase-bills/{own.PurchaseBillId}/attachment", new { fileId = other.BillFileId, version = 0 }))),
        // Returns and payments (WB-2.1.4): the bill, its line and the supplier are the company's own; the bill is locked after it is found.
        ["GET /v1/debit-notes query:supplierId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/debit-notes?supplierId={other.SupplierId}"))),
        ["GET /v1/debit-notes query:purchaseBillId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/debit-notes?purchaseBillId={other.PurchaseBillId}"))),
        ["POST /v1/debit-notes body:purchaseBillId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/debit-notes", ReturnBody(other.PurchaseBillId, own.PurchaseBillLineId)))),
        ["POST /v1/debit-notes body:lines.purchaseBillLineId"] = new(HttpStatusCode.BadRequest, (_, own, other) =>
            Task.FromResult(Posting("/v1/debit-notes", ReturnBody(own.PurchaseBillId, other.PurchaseBillLineId)))),
        ["GET /v1/sales-invoices query:customerId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/sales-invoices?customerId={other.CustomerId}"))),
        ["POST /v1/sales-invoices body:customerId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices", SaleBody(other.CustomerId, new { productId = own.ProductId, quantity = 1 })))),
        ["POST /v1/sales-invoices body:lines.productId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices", SaleBody(own.CustomerId, new { productId = other.ProductId, quantity = 1 })))),
        ["POST /v1/sales-invoices body:lines.batchId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices", SaleBody(own.CustomerId, new { productId = own.ProductId, quantity = 1, batchId = other.BatchId })))),
        ["POST /v1/sales-invoices body:deliveryChallanId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices", new { billType = "cash", deliveryChallanId = other.DeliveryChallanId, lines = new[] { new { deliveryChallanLineId = own.DeliveryChallanLineId, quantity = 1 } } }))),
        ["POST /v1/sales-invoices body:lines.deliveryChallanLineId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices", ChallanSale(own.DeliveryChallanId, other.DeliveryChallanLineId)))),
        ["POST /v1/sales-invoices/preview body:customerId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices/preview", SaleBody(other.CustomerId, new { productId = own.ProductId, quantity = 1 })))),
        ["POST /v1/sales-invoices/preview body:lines.productId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices/preview", SaleBody(own.CustomerId, new { productId = other.ProductId, quantity = 1 })))),
        ["POST /v1/sales-invoices/preview body:lines.batchId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices/preview", SaleBody(own.CustomerId, new { productId = own.ProductId, quantity = 1, batchId = other.BatchId })))),
        ["POST /v1/sales-invoices/preview body:deliveryChallanId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices/preview", new { billType = "cash", deliveryChallanId = other.DeliveryChallanId, lines = new[] { new { deliveryChallanLineId = own.DeliveryChallanLineId, quantity = 1 } } }))),
        ["POST /v1/sales-invoices/preview body:lines.deliveryChallanLineId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/sales-invoices/preview", ChallanSale(own.DeliveryChallanId, other.DeliveryChallanLineId)))),
        // Credit notes, delivery challans and the tax summary (WB-2.2.4): the invoice, its lines, the customer, the products, the batches and the challan are the company's own.
        ["GET /v1/credit-notes query:customerId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/credit-notes?customerId={other.CustomerId}"))),
        ["GET /v1/credit-notes query:salesInvoiceId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/credit-notes?salesInvoiceId={other.ReturnInvoiceId}"))),
        ["POST /v1/credit-notes body:salesInvoiceId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/credit-notes", CreditNoteBody(other.ReturnInvoiceId, own.ReturnInvoiceLineId)))),
        ["POST /v1/credit-notes body:lines.salesInvoiceLineId"] = new(HttpStatusCode.BadRequest, (_, own, other) =>
            Task.FromResult(Posting("/v1/credit-notes", CreditNoteBody(own.ReturnInvoiceId, other.ReturnInvoiceLineId)))),
        ["POST /v1/delivery-challans body:customerId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/delivery-challans", ChallanBody(other.CustomerId, own.ProductId, null)))),
        ["POST /v1/delivery-challans body:lines.productId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/delivery-challans", ChallanBody(own.CustomerId, other.ProductId, null)))),
        ["POST /v1/delivery-challans body:lines.batchId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/delivery-challans", ChallanBody(own.CustomerId, own.ProductId, other.BatchId)))),
        ["POST /v1/delivery-challans/{deliveryChallanId}/returns body:lines.deliveryChallanLineId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting($"/v1/delivery-challans/{own.DeliveryChallanId}/returns", new { lines = new[] { new { deliveryChallanLineId = other.DeliveryChallanLineId, quantity = 1 } } }))),
        // Receipts and the offline sync (WB-2.2.3): the customer, the invoices and the products are the company's own. The sync answers 200
        // with a result per item whatever it refuses, so the refusals of its items are asserted by BE-T-217.
        ["GET /v1/customer-receipts query:customerId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/customer-receipts?customerId={other.CustomerId}"))),
        ["GET /v1/customer-receipts query:salesInvoiceId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/customer-receipts?salesInvoiceId={other.OpenInvoiceId}"))),
        ["POST /v1/customer-receipts body:customerId"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Posting("/v1/customer-receipts", CustomerReceiptBody(other.CustomerId)))),
        ["POST /v1/customer-receipts body:allocations.salesInvoiceId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/customer-receipts", CustomerReceiptBody(own.CustomerId, other.OpenInvoiceId)))),
        ["POST /v1/customer-receipts/{customerReceiptId}/allocations body:allocations.salesInvoiceId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting($"/v1/customer-receipts/{own.CustomerReceiptId}/allocations", new { allocations = new[] { new { salesInvoiceId = other.OpenInvoiceId, amount = 1 } } }))),
        ["POST /v1/sync/sales-invoices body:items.clientId"] = new(HttpStatusCode.OK, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(other.SyncClientId, new { billType = "cash", lines = new[] { new { productId = own.ProductId, quantity = 1 } } })))),
        ["POST /v1/sync/sales-invoices body:items.invoice.customerId"] = new(HttpStatusCode.OK, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(Guid.NewGuid(), SaleBody(other.CustomerId, new { productId = own.ProductId, quantity = 1 }))))),
        ["POST /v1/sync/sales-invoices body:items.invoice.lines.productId"] = new(HttpStatusCode.OK, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(Guid.NewGuid(), SaleBody(own.CustomerId, new { productId = other.ProductId, quantity = 1 }))))),
        ["POST /v1/sync/sales-invoices body:items.invoice.lines.batchId"] = new(HttpStatusCode.OK, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(Guid.NewGuid(), SaleBody(own.CustomerId, new { productId = own.ProductId, quantity = 1, batchId = other.BatchId }))))),
        ["POST /v1/sync/sales-invoices body:items.invoice.deliveryChallanId"] = new(HttpStatusCode.OK, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(Guid.NewGuid(), new { billType = "cash", deliveryChallanId = other.DeliveryChallanId, lines = new[] { new { deliveryChallanLineId = own.DeliveryChallanLineId, quantity = 1 } } })))),
        ["POST /v1/sync/sales-invoices body:items.invoice.lines.deliveryChallanLineId"] = new(HttpStatusCode.OK, (_, own, other) =>
            Task.FromResult(Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(Guid.NewGuid(), ChallanSale(own.DeliveryChallanId, other.DeliveryChallanLineId))))),
        ["GET /v1/supplier-payments query:supplierId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/supplier-payments?supplierId={other.SupplierId}"))),
        ["POST /v1/supplier-payments body:supplierId"] = new(HttpStatusCode.NotFound, (_, _, other) =>
            Task.FromResult(Posting("/v1/supplier-payments", PaymentBody(other.SupplierId)))),
        ["POST /v1/supplier-payments body:allocations.purchaseBillId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/supplier-payments", PaymentBody(own.SupplierId, other.PurchaseBillId)))),
        ["POST /v1/supplier-payments/{supplierPaymentId}/allocations body:allocations.purchaseBillId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting($"/v1/supplier-payments/{own.SupplierPaymentId}/allocations", new { allocations = new[] { new { purchaseBillId = other.PurchaseBillId, amount = 1 } } }))),
        ["POST /v1/raw-materials body:defaultSupplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/raw-materials", MaterialBody(own, supplierId: other.SupplierId)))),
        ["PUT /v1/raw-materials/{rawMaterialId} body:defaultSupplierId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/raw-materials/{own.RawMaterialId}", MaterialBody(own, supplierId: other.SupplierId, version: await ListedVersionAsync(caller, "/v1/raw-materials", own.RawMaterialId)))),
        ["POST /v1/packing-items body:unitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/packing-items", new { name = $"Box {Guid.NewGuid():N}", kind = "box", unitId = other.UnitId }))),
        ["PUT /v1/packing-items/{packingItemId} body:unitId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/packing-items/{own.PackingItemId}", new { name = "Moved packing", kind = "box", unitId = other.UnitId, version = await ListedVersionAsync(caller, "/v1/packing-items", own.PackingItemId) })),
        ["POST /v1/labels body:productId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/labels", LabelBody(own, productId: other.ProductId)))),
        ["PUT /v1/labels/{labelId} body:productId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/labels/{own.LabelId}", LabelBody(own, productId: other.ProductId, version: await ListedVersionAsync(caller, "/v1/labels", own.LabelId)))),
        ["POST /v1/labels body:unitId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/labels", LabelBody(own, unitId: other.UnitId)))),
        ["PUT /v1/labels/{labelId} body:unitId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/labels/{own.LabelId}", LabelBody(own, unitId: other.UnitId, version: await ListedVersionAsync(caller, "/v1/labels", own.LabelId)))),
        ["POST /v1/labels body:designFileId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/labels", LabelBody(own, designFileId: other.DesignFileId)))),
        ["PUT /v1/labels/{labelId} body:designFileId"] = new(HttpStatusCode.NotFound, async (caller, own, other) =>
            Send(HttpMethod.Put, $"/v1/labels/{own.LabelId}", LabelBody(own, designFileId: other.DesignFileId, version: await ListedVersionAsync(caller, "/v1/labels", own.LabelId)))),
        ["GET /v1/labels query:productId"] = new(HttpStatusCode.OK, (_, _, other) =>
            Task.FromResult(Get($"/v1/labels?productId={other.ProductId}"))),
        ["POST /v1/stock/receipts body:stockItemId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/receipts", new { stockItemId = other.LotItemId, lines = new[] { new { quantity = 1, unitCost = 1 } } }))),
        ["POST /v1/stock/receipts body:lines.supplierId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/receipts", new { stockItemId = own.LotItemId, lines = new[] { new { quantity = 1, unitCost = 1, supplierId = other.SupplierId } } }))),
        ["POST /v1/stock/wastage body:stockItemId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/wastage", new { stockItemId = other.StockItemId, reason = "damage", quantity = 1 }))),
        ["POST /v1/stock/wastage body:holdingId"] = new(HttpStatusCode.NotFound, (_, own, other) =>
            Task.FromResult(Posting("/v1/stock/wastage", new { stockItemId = own.StockItemId, reason = "damage", quantity = 1, holdingId = other.BatchId }))),
    };

    /// <summary>Company lists and records without an id parameter: company B must see itself there, company A must not see B.</summary>
    private static readonly HashSet<string> CompanyReads =
    [
        "/v1/audit-log", "/v1/auth/sessions", "/v1/brands", "/v1/categories", "/v1/suppliers", "/v1/tax/rate-changes", "/v1/company/profile", "/v1/company/subscription", "/v1/company/subscription/invoices", "/v1/me", "/v1/notifications",
        "/v1/products", "/v1/roles", "/v1/staff", "/v1/unit-conversions", "/v1/units", "/v1/stock/adjustments", "/v1/approvals", "/v1/purchase-orders", "/v1/goods-receipts", "/v1/purchase-bills",
        "/v1/debit-notes", "/v1/supplier-payments", "/v1/payables/ageing", "/v1/customer-receipts", "/v1/receivables/ageing", "/v1/credit-notes", "/v1/delivery-challans",
        "/v1/customers", "/v1/sales-invoices", "/v1/sales/products",
        "/v1/raw-materials", "/v1/packing-items", "/v1/labels", "/v1/alerts", "/v1/stock/wastage", "/v1/stock/expiry", "/v1/stock/valuation",
    ];

    /// <summary>
    /// Reads without a route parameter that need a query: the cases of <see cref="ForeignIds"/> cover the unit conversion, and
    /// <see cref="ReadsWithoutAnId_NeverShowAnotherCompany"/> reads the stock list with its required <c>itemType</c>.
    /// </summary>
    private static readonly HashSet<string> QueryOnlyReads = ["/v1/units/convert", StockItems, "/v1/sales/tax-summary"];

    private const string StockItems = "/v1/stock/items";

    /// <summary>
    /// Reads that hold no id of any company (the company settings, the Master Configuration and the tax defaults have none; BE-T-135,
    /// BE-T-136, BE-T-138 and BE-T-143 check their isolation; the rest is seeded reference data).
    /// </summary>
    private static readonly HashSet<string> ReferenceReads =
        ["/health", "/v1/announcements/active", "/v1/company/master-configuration", "/v1/company/settings", "/v1/me/notification-preferences", "/v1/me/permissions", "/v1/modules", "/v1/notifications/unread-count", "/v1/reference/gst-states",
            "/v1/company/tax-defaults", "/v1/sales/turnover", "/v1/products/defaults", "/v1/reference/compliance-profiles", SeededList, "/v1/tax/rates", "/v1/tax/systems"];

    public CrossTenantSuite(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-073")]
    public async Task EveryRouteWithAnId_RefusesTheRecordsOfAnotherCompany()
    {
        var world = await SeedAsync();
        var (cases, uncovered) = Plan(Routes());
        Assert.True(uncovered.Count == 0, "Routes with a parameter that the cross-tenant suite does not cover:\n" + string.Join('\n', uncovered));
        Assert.True(cases.Count >= 20, $"Only {cases.Count} routes with an id were found.");
        // The exemptions are pinned: a new one needs this list changed, so it is seen in review.
        Assert.Equal(
            [
                "/v1/announcements/{announcementId}/dismiss", "/v1/company/master-configuration/{featureCode}", "/v1/exports/{entity}",
                "/v1/imports/{entity}", "/v1/imports/{entity}/template", "/v1/platform/reports/{report}", "/v1/shared/invoices/{token}",
            ],
            Routes().Where(r => r.Endpoint.Metadata.GetMetadata<CrossTenantExemptAttribute>() is not null)
                .Select(r => r.Path)
                .Where(path => !path.StartsWith("/openapi/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal));
        var before = await RowsOfAsync(world.B);
        var failures = new List<string>();

        foreach (var route in cases)
        {
            foreach (var (name, caller, actingAs) in world.CallersOfA)
            {
                var expected = route.IsPlatform || (actingAs && route.RefusesImpersonation) ? HttpStatusCode.Forbidden : HttpStatusCode.NotFound;
                using var request = route.Request(world.B);
                using var response = await caller.SendAsync(request);
                if (response.StatusCode != expected)
                {
                    failures.Add($"{name}: {route.Key} answered {(int)response.StatusCode}, expected {(int)expected}. {await response.Content.ReadAsStringAsync()}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join('\n', failures));
        Assert.Equal(before, await RowsOfAsync(world.B));

        // The control: the owner reaches the same record with the same request. Platform routes change company B for everyone, so
        // they come last, and deletes after the other methods.
        foreach (var route in cases.OrderBy(c => c.IsPlatform).ThenBy(c => c.Method == "DELETE").ThenBy(c => c.Method != "GET").ThenBy(c => c.Path, StringComparer.Ordinal))
        {
            using var request = route.Request(world.B);
            using var response = await (route.IsPlatform ? world.Platform : world.AdminB).SendAsync(request);
            Assert.True(
                IsReached(response.StatusCode),
                $"Control {route.Key} answered {(int)response.StatusCode}: the refusal above proves nothing. Register the id or a valid body. {await response.Content.ReadAsStringAsync()}");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-073")]
    public async Task EveryIdInAQueryOrBody_NeverReachesAnotherCompany()
    {
        var world = await SeedAsync();
        var found = await QueryAndBodyIdsAsync();
        Assert.True(found.Except(ForeignIds.Keys).ToList() is { Count: 0 }, "Query or body ids without a cross-tenant case: " + string.Join(", ", found.Except(ForeignIds.Keys)));
        Assert.True(ForeignIds.Keys.Except(found).ToList() is { Count: 0 }, "Cases for ids the API no longer takes: " + string.Join(", ", ForeignIds.Keys.Except(found)));
        var before = await RowsOfAsync(world.B);
        var idsOfB = await IdsOfAsync(world.B);
        var failures = new List<string>();

        foreach (var (key, foreign) in ForeignIds)
        {
            foreach (var (name, caller, actingAs) in world.CallersOfA)
            {
                var expected = actingAs && foreign.RefusedWhenActingAs ? HttpStatusCode.Forbidden : foreign.Expected;
                using var request = await foreign.Request(caller, world.A, world.B);
                using var response = await caller.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();
                if (response.StatusCode != expected)
                {
                    failures.Add($"{name}: {key} answered {(int)response.StatusCode}, expected {(int)expected}. {body}");
                }
                else if (expected == HttpStatusCode.OK && request.Method == HttpMethod.Get && JsonElement.Parse(body).GetProperty("totalCount").GetInt64() != 0)
                {
                    failures.Add($"{name}: {key} returned rows: {body}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join('\n', failures));
        Assert.Equal(before, await RowsOfAsync(world.B));
        // Nothing of company A points at a record of company B.
        var rowsOfA = await RowsOfAsync(world.A);
        Assert.All(idsOfB, id => Assert.DoesNotContain(id.ToString(), rowsOfA, StringComparison.OrdinalIgnoreCase));

        foreach (var (key, foreign) in ForeignIds.Where(f => !f.Value.NoControl))
        {
            var caller = foreign.Expected == HttpStatusCode.Forbidden ? world.Platform : world.AdminB;
            using var request = await foreign.Request(caller, world.B, world.B);
            using var response = await caller.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(IsReached(response.StatusCode), $"Control {key} answered {(int)response.StatusCode}: {body}");
            if (foreign.Expected == HttpStatusCode.OK && request.Method == HttpMethod.Get)
            {
                Assert.True(JsonElement.Parse(body).GetProperty("totalCount").GetInt64() > 0, $"Control {key} found nothing, so the empty answer above proves nothing.");
            }
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-073")]
    public async Task ReadsWithoutAnId_NeverShowAnotherCompany()
    {
        var world = await SeedAsync();
        var idsOfA = await IdsOfAsync(world.A);
        var idsOfB = await IdsOfAsync(world.B);
        var reads = Routes()
            .Where(r => r.Method is "GET" or "ANY" && r.Endpoint.RoutePattern.Parameters.Count == 0 && !QueryOnlyReads.Contains(r.Path))
            .ToList();
        var unknown = reads.Where(r => !IsPlatform(r.Endpoint) && !CompanyReads.Contains(r.Path) && !ReferenceReads.Contains(r.Path)).Select(r => r.Path).ToList();
        Assert.True(unknown.Count == 0, "Say whether these reads hold company records: " + string.Join(", ", unknown));
        Assert.Subset(reads.Select(r => r.Path).ToHashSet(), CompanyReads);

        foreach (var (_, path, endpoint) in reads)
        {
            foreach (var (name, caller, actingAs) in world.CallersOfA)
            {
                var expected = IsPlatform(endpoint) || (actingAs && RefusesImpersonation(endpoint)) ? HttpStatusCode.Forbidden : HttpStatusCode.OK;
                // The billing picker allows 25 rows a page at most (contract).
                var pageSize = PageSizeOf(path);
                using var response = await caller.GetAsync($"{path}?pageSize={pageSize}");
                var body = await response.Content.ReadAsStringAsync();
                Assert.True(response.StatusCode == expected, $"{name}: GET {path} answered {(int)response.StatusCode}, expected {(int)expected}. {body}");
                Assert.All(idsOfB, id => Assert.False(body.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase), $"{name}: GET {path} shows {id} of company B."));
                if (expected == HttpStatusCode.OK && path != SeededList && JsonElement.Parse(body).TryGetProperty("totalCount", out var total))
                {
                    // One page holds everything, so no row went unchecked.
                    Assert.True(total.GetInt64() <= 100, $"GET {path} has more rows than one page.");
                }
            }

            if (CompanyReads.Contains(path))
            {
                var own = await world.AdminB.GetStringAsync($"{path}?pageSize={PageSizeOf(path)}");
                Assert.True(idsOfB.Any(id => own.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)), $"Control GET {path} shows nothing of company B.");
                var mine = await world.AdminA.GetStringAsync($"{path}?pageSize={PageSizeOf(path)}");
                Assert.True(idsOfA.Any(id => mine.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)), $"GET {path} shows nothing of company A.");
            }
        }

        // The stock list needs its item type (TS-017.Q1); every type is read.
        foreach (var itemType in new[] { "finished-good", "raw-material", "packing", "label" })
        {
            var url = $"{StockItems}?itemType={itemType}&pageSize=100";
            Guid ItemOf(Records company) => itemType switch
            {
                "finished-good" => company.StockItemId,
                "raw-material" => company.LotItemId,
                "packing" => company.PackingStockItemId,
                _ => company.LabelStockItemId,
            };
            foreach (var (name, caller, _) in world.CallersOfA)
            {
                var body = (await ExpectAsync(caller.GetAsync(url), HttpStatusCode.OK)).GetRawText();
                Assert.All(idsOfB, id => Assert.False(body.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase), $"{name}: GET {url} shows {id} of company B."));
                Assert.Contains(ItemOf(world.A).ToString(), body, StringComparison.OrdinalIgnoreCase);
            }

            Assert.Contains(ItemOf(world.B).ToString(), await world.AdminB.GetStringAsync(url), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>A new tenant table has to be given a record here, or the checks above would pass on empty answers.</summary>
    [Fact]
    [Trait("Scenario", "BE-T-073")]
    public async Task Seed_HasARecordOfBothCompaniesInEveryTenantTable()
    {
        var world = await SeedAsync();
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        var tables = await TenantTablesAsync(connection);
        Assert.Contains("users", tables);
        foreach (var table in tables)
        {
            foreach (var company in new[] { world.A, world.B })
            {
                await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\" WHERE company_id = @company", connection);
                command.Parameters.AddWithValue("company", company.CompanyId);
                Assert.True((long)(await command.ExecuteScalarAsync())! > 0, $"The seed has no row of company {company.CompanyId} in {table}.");
            }
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-073")]
    public void Plan_ReportsEveryIdRouteWithoutCoverage()
    {
        var (cases, uncovered) = Plan(ApiRoutes.Of(
        [
            Route("GET", "/v1/invoices/{invoiceId:guid}"),
            Route("GET", "/v1/roles/{roleId:guid}/history/{entryId:guid}"),
            Route(null, "/v1/staff/{userId:guid}/notes"),
            Route("GET", "/v1/roles/{roleId:guid}/history"),
            Route("GET", "/v1/themes/{name}", new CrossTenantExemptAttribute("A platform theme, no company data.")),
        ]));

        Assert.Equal(["GET /v1/roles/{roleId}/history"], cases.Select(c => c.Key));
        Assert.Equal(3, uncovered.Count);
        Assert.Contains(uncovered, u => u.StartsWith("GET /v1/invoices/{invoiceId}", StringComparison.Ordinal));
        Assert.Contains(uncovered, u => u.StartsWith("GET /v1/roles/{roleId}/history/{entryId}", StringComparison.Ordinal));
        Assert.Contains(uncovered, u => u.StartsWith("ANY /v1/staff/{userId}/notes", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-073")]
    public void Exemption_NeedsAReason() => Assert.Throws<ArgumentException>(() => new CrossTenantExemptAttribute(" "));

    private static (List<RouteCase> Cases, List<string> Uncovered) Plan(IEnumerable<(string Method, string Path, RouteEndpoint Endpoint)> routes)
    {
        var cases = new List<RouteCase>();
        var uncovered = new List<string>();
        foreach (var (method, path, endpoint) in routes)
        {
            if (endpoint.RoutePattern.Parameters.Count == 0 || endpoint.Metadata.GetMetadata<CrossTenantExemptAttribute>() is not null)
            {
                continue;
            }

            var unknown = endpoint.RoutePattern.Parameters
                .Select(p => UpTo(path, p.Name))
                .Where(prefix => !RouteIds.ContainsKey(prefix))
                .ToList();
            if (method == "ANY" || unknown.Count > 0)
            {
                uncovered.Add($"{method} {path}: add the method, the record behind each parameter to RouteIds ({string.Join(", ", unknown)}) or a reasoned [CrossTenantExempt].");
                continue;
            }

            cases.Add(new RouteCase(method, path, IsPlatform(endpoint), RefusesImpersonation(endpoint)));
        }

        return (cases, uncovered);
    }

    private static string UpTo(string path, string parameter)
    {
        var token = "{" + parameter + "}";
        return path[..(path.IndexOf(token, StringComparison.Ordinal) + token.Length)];
    }

    private static bool HasPolicy(Endpoint endpoint, string policy) =>
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == policy);

    private static bool IsPlatform(Endpoint endpoint) => HasPolicy(endpoint, AuthorizationExtensions.SuperAdminPolicy);

    /// <summary>The Company Admin policy asks for the role itself, which a 'login as' token does not carry.</summary>
    private static bool RefusesImpersonation(Endpoint endpoint) =>
        HasPolicy(endpoint, AuthorizationExtensions.NotImpersonatingPolicy) || HasPolicy(endpoint, AuthorizationExtensions.CompanyAdminPolicy);

    /// <summary>Neither refused nor rejected: success, or a business answer such as a version conflict.</summary>
    private static bool IsReached(HttpStatusCode status) =>
        (int)status < 500 && status is not (HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            or HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.UnsupportedMediaType);

    private static RouteEndpoint Route(string? method, string pattern, params object[] metadata)
    {
        object[] all = method is null ? metadata : [new HttpMethodMetadata([method]), .. metadata];
        return new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0, new EndpointMetadataCollection(all), pattern);
    }

    private static HttpRequestMessage Get(string url) => new(HttpMethod.Get, url);

    private static HttpRequestMessage Send(HttpMethod method, string url, object body) => new(method, url) { Content = JsonContent.Create(body) };

    /// <summary>A POST to a stock posting route, which requires an Idempotency-Key.</summary>
    private static HttpRequestMessage Posting(string url, object body)
    {
        var request = Send(HttpMethod.Post, url, body);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return request;
    }

    private static string NewEmail() => $"cross.{Guid.NewGuid():N}@example.test";

    private static object PlanBody(string name, long version = 0) => new
    {
        name,
        planType = "inventory",
        version,
        cycles = new[] { new { cycle = "monthly", price = 499, trialDays = 0, graceDays = 3, ecommerce = false, modules = new[] { "brands", "categories", "products", "stock", "suppliers", "tax", "units", "raw_materials", "packing_items", "labels", "alerts", "purchase_orders", "goods_receipts", "purchase_bills", "purchase_returns", "supplier_payments", "customers", "sales_invoices", "customer_receipts", "sales_returns", "delivery_challans" } } },
    };

    private static object EveryPermission() => Permissions([.. ModuleCatalogue.Everything.Grants.Select(g => g.ToString())]);

    /// <summary>The current version of the record, or 0 when the caller may not read it (the request is then refused anyway).</summary>
    private static async Task<long> VersionAsync(HttpClient caller, string url)
    {
        using var response = await caller.GetAsync(url);
        return response.IsSuccessStatusCode ? (await ReadJsonAsync(response)).GetProperty("version").GetInt64() : 0;
    }

    private IEnumerable<(string Method, string Path, RouteEndpoint Endpoint)> Routes() =>
        ApiRoutes.Of(Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints);

    /// <summary>One record of everything a company owns, for both companies, made through the API.</summary>
    private async Task<World> SeedAsync()
    {
        var platform = await AsAsync(SuperAdminId);
        var a = await SeedCompanyAsync(platform, CompanyA, AshaId, "Alpha");
        var b = await SeedCompanyAsync(platform, CompanyB, ChitraId, "Beta");
        var (actingAsA, _) = await LoginAsAsync(platform, CompanyA);
        return new World(a.Records, b.Records, platform, a.Admin, b.Admin, actingAsA);
    }

    private async Task<(Records Records, HttpClient Admin)> SeedCompanyAsync(HttpClient platform, Guid companyId, Guid adminId, string name)
    {
        var adminRole = await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/admin-roles", new { name = $"{name} admin access", permissions = EveryPermission() }),
            HttpStatusCode.Created);
        var adminRoleId = adminRole.GetProperty("id").GetGuid();
        await ChangeUserAsync(adminId, u => u.AssignAdminRole(adminRoleId));

        using var logoForm = Upload(Png(1024), "logo.png", "company-logo");
        var logoId = (await ExpectAsync(platform.PostAsync("/v1/files", logoForm), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var company = $"{Platform}/{companyId}";
        await ExpectAsync(
            platform.PatchAsJsonAsync(company, new { version = await VersionAsync(platform, company), logoFileId = logoId }), HttpStatusCode.OK);
        // History rows; done before the company signs in, because a suspension ends every session.
        await ExpectAsync(StatusAsync(platform, companyId, "suspend"), HttpStatusCode.OK);
        await ExpectAsync(StatusAsync(platform, companyId, "reactivate"), HttpStatusCode.OK);
        var planId = (await ExpectAsync(platform.PostAsJsonAsync("/v1/platform/plans", PlanBody($"{name} plan")), HttpStatusCode.Created))
            .GetProperty("id").GetGuid();
        await ExpectAsync(
            platform.PostAsJsonAsync($"{company}/subscription/actions", new { action = "assign", reason = "First plan", planId, cycle = "monthly" }),
            HttpStatusCode.OK);

        var admin = await AsAsync(adminId);
        using var roleRequest = Send(HttpMethod.Post, "/v1/roles", new { name = $"{name} counter", permissions = Permissions("staff:view") });
        roleRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var roleId = (await ExpectAsync(admin.SendAsync(roleRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var fileId = await UploadAsync(admin);
        await ExpectAsync(
            admin.PatchAsJsonAsync("/v1/me", new { version = await VersionAsync(admin, "/v1/me"), photoFileId = fileId }), HttpStatusCode.OK);
        var staff = await ExpectAsync(
            admin.PostAsJsonAsync("/v1/staff", new { fullName = $"{name} Staff", email = NewEmail(), roleIds = new[] { roleId }, photoFileId = fileId }),
            HttpStatusCode.Created);

        // A second device of the Admin: its session is the one asked for, so that ending it leaves the first signed in.
        using var other = await AsAsync(adminId);
        var sessions = await ExpectAsync(other.GetAsync("/v1/auth/sessions"), HttpStatusCode.OK);
        var sessionId = sessions.GetProperty("items").EnumerateArray().Single(s => s.GetProperty("current").GetBoolean()).GetProperty("id").GetGuid();

        var notification = new Notification
        {
            CompanyId = companyId,
            UserId = adminId,
            Type = NotificationType.PaymentReceived,
            Title = $"{name} payment",
            Body = $"{name} payment received.",
        };
        await using (var db = Factory.CreateDbContext(companyId))
        {
            db.Notifications.Add(notification);
            db.NotificationPreferences.Add(new NotificationPreference
            {
                CompanyId = companyId,
                UserId = adminId,
                Type = NotificationType.PaymentReceived,
                EmailEnabled = true,
            });
            // Written by the usage flush in the API; a row here, so the test does not wait for it.
            db.UsageCounters.Add(new UsageCounter { CompanyId = companyId, Metric = "seed", Period = "2026-10", Value = 1 });
            await db.SaveChangesAsync();
        }

        // Made through the API; the series row it counts in is the platform's and holds no company.
        var settings = await ExpectAsync(platform.GetAsync("/v1/platform/settings"), HttpStatusCode.OK);
        await ExpectAsync(
            platform.PutAsJsonAsync("/v1/platform/settings", new
            {
                version = settings.GetProperty("version").GetInt64(),
                billing = new
                {
                    legalName = "Test Platform",
                    gstin = TestCompanies.Gstin("24", "TESTP0000T"),
                    address = "1 Dummy Street",
                    sac = "999999",
                    taxRate = 18,
                    invoicePrefix = "KLG",
                },
            }),
            HttpStatusCode.OK);
        var invoiceId = (await ExpectAsync(
                platform.PostAsJsonAsync(
                    "/v1/platform/subscription-invoices",
                    new { companyId, periodStart = DateOnly.FromDateTime(Factory.Clock.UtcNow.UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }),
                HttpStatusCode.Created))
            .GetProperty("id").GetGuid();

        // Written by the payment of an invoice; a row here, so the invoice stays unpaid for the control request.
        await using (var db = Factory.CreateDbContext(companyId))
        {
            db.SubscriptionPayments.Add(new SubscriptionPayment
            {
                CompanyId = companyId,
                InvoiceId = invoiceId,
                Channel = PaymentChannel.Razorpay,
                Status = PaymentStatus.Failed,
                Amount = 1,
            });
            await db.SaveChangesAsync();
        }

        await ExpectAsync(
            admin.PatchAsJsonAsync("/v1/company/settings", new { version = 0, invoicePrefix = "CT" }), HttpStatusCode.OK);
        await ExpectAsync(
            admin.PutAsJsonAsync("/v1/company/master-configuration/payroll", new { enabled = true, version = 0 }), HttpStatusCode.OK);
        var boxId = await CreateUnitAsync(admin, "box");
        var baseUnitId = await CreateUnitAsync(admin, "pcs");
        var unitId = await CreateUnitAsync(admin, "kg");
        using var conversionRequest = Send(HttpMethod.Post, "/v1/unit-conversions", new { fromUnitId = boxId, toUnitId = baseUnitId, factor = 12 });
        conversionRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var conversionId = (await ExpectAsync(admin.SendAsync(conversionRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var ownCategoryId = await CreateAsync(admin, "/v1/categories", new { name = $"{name} tools", profileCode = "other" });
        var subCategoryId = await CreateAsync(admin, "/v1/categories", new { name = $"{name} drills", profileCode = "other", parentId = ownCategoryId });
        var brandId = await CreateAsync(admin, "/v1/brands", new { name = $"{name} brand" });
        var supplierId = await CreateAsync(admin, "/v1/suppliers", new { name = $"{name} supplier", stateCode = "24" });
        await ExpectAsync(
            admin.PutAsJsonAsync("/v1/company/tax-defaults", new { cgstRate = 9, sgstRate = 9, igstRate = 18, pricesIncludeTax = false, version = 0 }),
            HttpStatusCode.OK);

        // A product with an image, in the category above.
        var productId = await CreateAsync(admin, "/v1/products", ProductBody(baseUnitId, ownCategoryId, $"{name} product"));
        using var photo = Upload(TestImages.Noise(40, 40), "photo.png", "product-image");
        var imageFileId = (await ExpectAsync(admin.PostAsync("/v1/files", photo), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await ExpectAsync(
            admin.PutAsJsonAsync($"/v1/products/{productId}/images", new { fileIds = new[] { imageFileId }, version = await VersionAsync(admin, $"/v1/products/{productId}") }),
            HttpStatusCode.OK);

        var upload = new HttpRequestMessage(HttpMethod.Post, "/v1/imports/brands")
        {
            Content = new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"name\r\n{name} imported brand")), "file", "brands.csv" } },
        };
        upload.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var importJobId = (await ExpectAsync(admin.SendAsync(upload), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var importRowId = (await ExpectAsync(admin.GetAsync($"/v1/import-jobs/{importJobId}/rows"), HttpStatusCode.OK))
            .GetProperty("items")[0].GetProperty("id").GetGuid();

        // Platform records: no company owns them.
        var announcementId = (await ExpectAsync(
                platform.PostAsJsonAsync("/v1/platform/announcements", new { kind = "maintenance", title = $"{name} notice", body = "Dummy text.", startsAt = "2026-01-05T00:00:00Z" }),
                HttpStatusCode.Created))
            .GetProperty("id").GetGuid();
        var categoryId = (await ExpectAsync(
                platform.PostAsJsonAsync("/v1/platform/global-categories", new { name = $"{name} goods", profileCode = "other" }),
                HttpStatusCode.Created))
            .GetProperty("id").GetGuid();

        // A closed offboarding request, so the company stays as it is.
        var offboarding = new OffboardingRequest
        {
            CompanyId = companyId,
            Reason = "Closed request",
            RequestedBy = SuperAdminId,
            RetentionUntil = new DateOnly(2027, 1, 1),
        };
        offboarding.Cancel(Factory.Clock.UtcNow);
        await using (var db = Factory.CreateDbContext(companyId))
        {
            db.OffboardingRequests.Add(offboarding);
            await db.SaveChangesAsync();
        }

        // Stock: a batch of the product; one raw material, packing item and label (with its design file), a priced stock-in whose lot has
        // expired, a wastage entry and the alert of the daily job; and below, a staff adjustment that waits as an approval request.
        var stockItemId = (await ExpectAsync(admin.GetAsync($"/v1/products/{productId}"), HttpStatusCode.OK)).GetProperty("stockItemId").GetGuid();
        var batchId = await OpenStockAsync(admin, new { stockItemId, lines = new[] { new { quantity = 100, unitCost = 100, expiryDate = "2030-12-31" } } });
        using var materialRequest = Posting("/v1/raw-materials", new { code = "RM-X", name = $"{name} material", unitId = baseUnitId, categoryId = ownCategoryId, defaultSupplierId = supplierId });
        var material = await ExpectAsync(admin.SendAsync(materialRequest), HttpStatusCode.Created);
        using var packingRequest = Posting("/v1/packing-items", new { name = $"{name} box", kind = "box", unitId = baseUnitId });
        var packing = await ExpectAsync(admin.SendAsync(packingRequest), HttpStatusCode.Created);
        using var design = Upload("%PDF-1.7 sample"u8.ToArray(), "design.pdf", "label-design");
        var designFileId = (await ExpectAsync(admin.PostAsync("/v1/files", design), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var labelRequest = Posting("/v1/labels", new { name = $"{name} label", productId, size = "1 kg", language = "English", unitId = baseUnitId, designFileId });
        var label = await ExpectAsync(admin.SendAsync(labelRequest), HttpStatusCode.Created);
        var lotItemId = material.GetProperty("stockItemId").GetGuid();
        await OpenStockAsync(admin, new { stockItemId = lotItemId, lines = new[] { new { quantity = 10, unitCost = 5, supplierId, expiryDate = "2026-11-01" } } });
        await Factory.ExecuteAsOwnerAsync($"update stock_items set min_stock_qty = 100 where id = '{lotItemId}'");
        using var wastage = Posting("/v1/stock/wastage", new { stockItemId = lotItemId, reason = "damage", quantity = 1 });
        await ExpectAsync(admin.SendAsync(wastage), HttpStatusCode.Created);
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(StockAlertJob.JobName, CancellationToken.None));
        var alertId = (await ExpectAsync(admin.GetAsync("/v1/alerts"), HttpStatusCode.OK)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var lowStockAlertId = (await ExpectAsync(admin.GetAsync("/v1/alerts?kind=low-stock"), HttpStatusCode.OK)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var clerk = await AsAsync(await AddStaffAsync(companyId, $"{name} Clerk", await AddRoleAsync(companyId, $"{name} stock clerk", "stock:view", "stock:edit")));
        using var adjustment = Posting("/v1/stock/adjustments", new { stockItemId, direction = "reduce", quantity = 60, reason = "Damaged in store" });
        var approvalId = (await ExpectAsync(clerk.SendAsync(adjustment), HttpStatusCode.Accepted)).GetProperty("approvalRequestId").GetGuid();

        using var orderRequest = Posting("/v1/purchase-orders", new { supplierId, lines = new[] { new { stockItemId = lotItemId, quantity = 1, rate = 10, igstRate = 0 } } });
        var purchaseOrderId = (await ExpectAsync(admin.SendAsync(orderRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        // A second order, approved and partly received, with a photo on the receipt and one still unused.
        using var receivableRequest = Posting("/v1/purchase-orders", new { supplierId, lines = new[] { new { stockItemId = lotItemId, quantity = 10, rate = 10, igstRate = 0 } } });
        var receivable = await ExpectAsync(admin.SendAsync(receivableRequest), HttpStatusCode.Created);
        var receivedOrderId = receivable.GetProperty("id").GetGuid();
        using var submit = Posting($"/v1/purchase-orders/{receivedOrderId}/submit", new { version = receivable.GetProperty("version").GetInt64() });
        await ExpectAsync(admin.SendAsync(submit), HttpStatusCode.OK);
        var receivedOrderLineId = receivable.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var photoIds = new List<Guid>();
        foreach (var side in new[] { 41, 42 })
        {
            using var delivery = Upload(TestImages.Noise(side, side), "photo.png", "delivery-photo");
            photoIds.Add((await ExpectAsync(admin.PostAsync("/v1/files", delivery), HttpStatusCode.Created)).GetProperty("id").GetGuid());
        }

        using var receiptRequest = Posting("/v1/goods-receipts", ReceiptBody(receivedOrderId, receivedOrderLineId, photoIds[0], quantity: 3));
        var goodsReceiptId = (await ExpectAsync(admin.SendAsync(receiptRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        // A bill on that receipt with its file attached, and one file still unused.
        var goodsReceiptLineId = (await ExpectAsync(admin.GetAsync($"/v1/goods-receipts/{goodsReceiptId}"), HttpStatusCode.OK)).GetProperty("lines")[0].GetProperty("id").GetGuid();
        var billFileIds = new List<Guid>();
        foreach (var file in new[] { "one.pdf", "two.pdf" })
        {
            using var document = Upload("%PDF-1.7 sample"u8.ToArray(), file, "purchase-bill");
            billFileIds.Add((await ExpectAsync(admin.PostAsync("/v1/files", document), HttpStatusCode.Created)).GetProperty("id").GetGuid());
        }

        using var billRequest = Posting("/v1/purchase-bills", BillBody(supplierId, ReceiptBillLine(goodsReceiptLineId), goodsReceiptId, billFileIds[0]));
        var purchaseBillId = (await ExpectAsync(admin.SendAsync(billRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var purchaseBillLineId = (await ExpectAsync(admin.GetAsync($"/v1/purchase-bills/{purchaseBillId}"), HttpStatusCode.OK)).GetProperty("lines")[0].GetProperty("id").GetGuid();

        // A payment with 1 set against the bill and the rest an advance, and a return of the unit the bill holds.
        using var paymentRequest = Posting("/v1/supplier-payments", PaymentBody(supplierId, purchaseBillId));
        var supplierPaymentId = (await ExpectAsync(admin.SendAsync(paymentRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var returnRequest = Posting("/v1/debit-notes", ReturnBody(purchaseBillId, purchaseBillLineId));
        var debitNoteId = (await ExpectAsync(admin.SendAsync(returnRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var customerId = await CreateAsync(admin, "/v1/customers", new { name = $"{name} customer", stateCode = "24" });
        using var saleRequest = Posting("/v1/sales-invoices", SaleBody(customerId, new { productId, quantity = 1 }));
        var salesInvoiceId = (await ExpectAsync(admin.SendAsync(saleRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        // An invoice on credit with 1 of a receipt set against it and the rest of the receipt an advance, and one queued offline invoice.
        using var creditRequest = Posting("/v1/sales-invoices", new { billType = "credit", customerId, lines = new[] { new { productId, quantity = 1 } } });
        var openInvoiceId = (await ExpectAsync(admin.SendAsync(creditRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var customerReceiptRequest = Posting("/v1/customer-receipts", CustomerReceiptBody(customerId, openInvoiceId));
        var customerReceiptId = (await ExpectAsync(admin.SendAsync(customerReceiptRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        // An invoice of 2 units with a credit note of 1, and a challan of 2 units.
        using var returnInvoiceRequest = Posting("/v1/sales-invoices", SaleBody(customerId, new { productId, quantity = 2 }));
        var returnInvoice = await ExpectAsync(admin.SendAsync(returnInvoiceRequest), HttpStatusCode.Created);
        var returnInvoiceId = returnInvoice.GetProperty("id").GetGuid();
        var returnInvoiceLineId = returnInvoice.GetProperty("lines")[0].GetProperty("id").GetGuid();
        using var creditNoteRequest = Posting("/v1/credit-notes", CreditNoteBody(returnInvoiceId, returnInvoiceLineId));
        var creditNoteId = (await ExpectAsync(admin.SendAsync(creditNoteRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var challanRequest = Posting("/v1/delivery-challans", ChallanBody(customerId, productId, null));
        var challan = await ExpectAsync(admin.SendAsync(challanRequest), HttpStatusCode.Created);
        var syncClientId = Guid.NewGuid();
        using var syncRequest = Send(HttpMethod.Post, "/v1/sync/sales-invoices", SyncBody(syncClientId, new { billType = "cash", lines = new[] { new { productId, quantity = 1 } } }));
        Assert.Equal("accepted", (await ExpectAsync(admin.SendAsync(syncRequest), HttpStatusCode.OK)).GetProperty("results")[0].GetProperty("result").GetString());

        using var shareRequest = Posting($"/v1/sales-invoices/{salesInvoiceId}/share-links", new { channel = "link" });
        var shareLinkId = (await ExpectAsync(admin.SendAsync(shareRequest), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var records = new Records(companyId, adminId, adminRoleId, logoId, roleId, fileId, staff.GetProperty("id").GetGuid(), sessionId, planId, notification.Id, invoiceId, announcementId, categoryId, offboarding.Id, unitId, baseUnitId, conversionId, ownCategoryId, subCategoryId, brandId, supplierId, importJobId, importRowId, productId, imageFileId)
        {
            StockItemId = stockItemId,
            BatchId = batchId,
            LotItemId = lotItemId,
            RawMaterialId = material.GetProperty("id").GetGuid(),
            PackingItemId = packing.GetProperty("id").GetGuid(),
            PackingStockItemId = packing.GetProperty("stockItemId").GetGuid(),
            LabelId = label.GetProperty("id").GetGuid(),
            LabelStockItemId = label.GetProperty("stockItemId").GetGuid(),
            DesignFileId = designFileId,
            AlertId = alertId,
            PurchaseOrderId = purchaseOrderId,
            ReceivedOrderId = receivedOrderId,
            ReceivedOrderLineId = receivedOrderLineId,
            GoodsReceiptId = goodsReceiptId,
            GoodsReceiptLineId = goodsReceiptLineId,
            PurchaseBillId = purchaseBillId,
            PurchaseBillLineId = purchaseBillLineId,
            SupplierPaymentId = supplierPaymentId,
            DebitNoteId = debitNoteId,
            BillFileId = billFileIds[0],
            SpareBillFileId = billFileIds[1],
            ReceiptPhotoFileId = photoIds[0],
            SparePhotoFileId = photoIds[1],
            LowStockAlertId = lowStockAlertId,
            ApprovalId = approvalId,
            CustomerId = customerId,
            SalesInvoiceId = salesInvoiceId,
            OpenInvoiceId = openInvoiceId,
            CustomerReceiptId = customerReceiptId,
            ReturnInvoiceId = returnInvoiceId,
            ReturnInvoiceLineId = returnInvoiceLineId,
            CreditNoteId = creditNoteId,
            DeliveryChallanId = challan.GetProperty("id").GetGuid(),
            DeliveryChallanLineId = challan.GetProperty("lines")[0].GetProperty("id").GetGuid(),
            SyncClientId = syncClientId,
            ShareLinkId = shareLinkId,
        };
        return (records, admin);
    }

    /// <summary>Units of the line of an order received.</summary>
    private static object ReceiptBody(Guid purchaseOrderId, Guid purchaseOrderLineId, Guid? photoFileId = null, int quantity = 1) => new
    {
        purchaseOrderId,
        photoFileIds = photoFileId is { } id ? new[] { id } : [],
        lines = new[] { new { purchaseOrderLineId, quantity } },
    };

    /// <summary>A bill with one line; its number is new every time.</summary>
    private static object BillBody(Guid supplierId, object line, Guid? goodsReceiptId = null, Guid? attachmentFileId = null) => new
    {
        supplierId,
        supplierBillNumber = "X-" + Guid.NewGuid().ToString("N")[..20],
        billDate = "2026-01-05",
        goodsReceiptId,
        attachmentFileId,
        lines = new[] { line },
    };

    /// <summary>One unit of a bill line returned to the supplier.</summary>
    private static int PageSizeOf(string path) => path == "/v1/sales/products" ? 25 : 100;

    /// <summary>A receipt of 10 from the customer, with 1 set against the invoice when one is named.</summary>
    private static object CustomerReceiptBody(Guid customerId, Guid? salesInvoiceId = null) => new
    {
        customerId,
        amount = 10,
        mode = "cash",
        allocations = salesInvoiceId is { } id ? (object)new[] { new { salesInvoiceId = id, amount = 1 } } : Array.Empty<object>(),
    };

    /// <summary>One queued offline invoice; the device time is near the fake clock of the suite.</summary>
    private static object SyncBody(Guid clientId, object invoice) =>
        new { items = new[] { new { kind = "sales-invoice", clientId, deviceCreatedAt = "2026-11-15T09:30:00Z", invoice } } };

    private static object SaleBody(Guid customerId, object line) =>
        new { billType = "cash", customerId, lines = new[] { line }, charges = new[] { new { label = "Packing", amount = 1, igstRate = 0 } } };

    /// <summary>A bill of one unit of a challan line, the challan and the line given.</summary>
    private static object ChallanSale(Guid deliveryChallanId, Guid deliveryChallanLineId) =>
        new { billType = "cash", deliveryChallanId, lines = new[] { new { deliveryChallanLineId, quantity = 1 } } };

    private static object CreditNoteBody(Guid salesInvoiceId, Guid salesInvoiceLineId) => new
    {
        salesInvoiceId,
        reason = "Cross-tenant check",
        lines = new[] { new { salesInvoiceLineId, quantity = 1 } },
    };

    private static object ChallanBody(Guid customerId, Guid productId, Guid? batchId) => new
    {
        purpose = "on-approval",
        customerId,
        lines = new[] { new { productId, quantity = 1, batchId } },
    };

    private static object ReturnBody(Guid purchaseBillId, Guid purchaseBillLineId) => new
    {
        purchaseBillId,
        reason = "Cross-tenant check",
        lines = new[] { new { purchaseBillLineId, quantity = 1 } },
    };

    /// <summary>An advance of 5, or 1 of it set against the bill.</summary>
    private static object PaymentBody(Guid supplierId, Guid? purchaseBillId = null) => new
    {
        supplierId,
        amount = 5,
        mode = "cash",
        allocations = purchaseBillId is { } id ? new[] { new { purchaseBillId = id, amount = 1 } } : [],
    };

    /// <summary>One unit of a received line.</summary>
    private static object ReceiptBillLine(Guid goodsReceiptLineId) => new { goodsReceiptLineId, quantity = 1, rate = 1, igstRate = 0 };

    /// <summary>A valid raw material of the company with any reference replaced; its code is new every time.</summary>
    private static object MaterialBody(Records own, Guid? unitId = null, Guid? categoryId = null, Guid? supplierId = null, long version = 0) => new
    {
        code = "X-" + Guid.NewGuid().ToString("N")[..20],
        name = "Cross-tenant material",
        unitId = unitId ?? own.BaseUnitId,
        categoryId,
        defaultSupplierId = supplierId,
        version,
    };

    private static object LabelBody(Records own, Guid? productId = null, Guid? unitId = null, Guid? designFileId = null, long version = 0) => new
    {
        name = "Cross-tenant label",
        productId = productId ?? own.ProductId,
        size = Guid.NewGuid().ToString("N")[..20],
        language = "English",
        unitId = unitId ?? own.BaseUnitId,
        designFileId,
        version,
    };

    /// <summary>The version of a record that has a list but no read of its own.</summary>
    private static async Task<long> ListedVersionAsync(HttpClient client, string list, Guid id) =>
        (await ExpectAsync(client.GetAsync($"{list}?pageSize=100"), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == id).GetProperty("version").GetInt64();

    /// <summary>Opening stock of one line; the id of the batch or lot it made.</summary>
    private static async Task<Guid> OpenStockAsync(HttpClient admin, object body)
    {
        using var request = Posting("/v1/stock/opening", body);
        return (await ExpectAsync(admin.SendAsync(request), HttpStatusCode.Created)).GetProperty("movements")[0].GetProperty("holdingId").GetGuid();
    }

    /// <summary>A valid product that needs no tax default; its SKU is new every time.</summary>
    private static Dictionary<string, object?> ProductBody(Guid unitId, Guid categoryId, string name) => new()
    {
        ["name"] = name,
        ["sku"] = "X-" + Guid.NewGuid().ToString("N"),
        ["categoryId"] = categoryId,
        ["unitId"] = unitId,
        ["mrp"] = 100,
        ["sellingPrice"] = 95,
        ["hsnCode"] = "2106",
        ["taxType"] = "exempt",
        ["taxOnDefault"] = false,
    };

    /// <summary>A product of the company with some of the records it names replaced.</summary>
    private static Dictionary<string, object?> ProductBody(Records own, Guid? categoryId = null, Guid? globalCategoryId = null, Guid? brandId = null, Guid? unitId = null)
    {
        var body = ProductBody(unitId ?? own.BaseUnitId, categoryId ?? own.OwnCategoryId, "Cross-tenant product");
        if (globalCategoryId is { } global)
        {
            body.Remove("categoryId");
            body["globalCategoryId"] = global;
        }

        if (brandId is { } brand)
        {
            body["brandId"] = brand;
        }

        return body;
    }

    private static async Task<HttpRequestMessage> ProductUpdateAsync(
        HttpClient caller, Records own, Guid? categoryId = null, Guid? globalCategoryId = null, Guid? brandId = null, Guid? unitId = null)
    {
        var body = ProductBody(own, categoryId, globalCategoryId, brandId, unitId);
        body["version"] = await VersionAsync(caller, $"/v1/products/{own.ProductId}");
        return Send(HttpMethod.Put, $"/v1/products/{own.ProductId}", body);
    }

    private static Task<Guid> CreateUnitAsync(HttpClient admin, string code) =>
        CreateAsync(admin, "/v1/units", new { code, name = code, decimals = 0 });

    /// <summary>The version of an own category as the list shows it, or 0 when the caller does not see it.</summary>
    private static async Task<long> CategoryVersionAsync(HttpClient caller, Guid categoryId)
    {
        using var response = await caller.GetAsync("/v1/categories?scope=own&pageSize=100");
        if (!response.IsSuccessStatusCode)
        {
            return 0;
        }

        var items = (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray();
        return items.Where(c => c.GetProperty("id").GetGuid() == categoryId).Select(c => c.GetProperty("version").GetInt64()).FirstOrDefault();
    }

    private static async Task<Guid> CreateAsync(HttpClient admin, string url, object body)
    {
        using var request = Send(HttpMethod.Post, url, body);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return (await ExpectAsync(admin.SendAsync(request), HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task<List<string>> TenantTablesAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' AND column_name = 'company_id' AND table_name <> @test ORDER BY table_name",
            connection);
        command.Parameters.AddWithValue("test", TestTable);
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    /// <summary>Every row of the company as text: the company itself, its tenant tables and its admin role.</summary>
    private async Task<string> RowsOfAsync(Records company)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        var queries = (await TenantTablesAsync(connection)).Select(t => (Table: t, Where: "company_id = @company"))
            .Append(("companies", "id = @company"))
            .Append(("admin_roles", "id = @adminRole"))
            .Append(("admin_role_permissions", "admin_role_id = @adminRole"));
        var rows = new System.Text.StringBuilder();
        foreach (var (table, where) in queries)
        {
            await using var command = new NpgsqlCommand($"SELECT coalesce(string_agg(t::text, E'\\n' ORDER BY t::text), '') FROM \"{table}\" t WHERE {where}", connection);
            command.Parameters.AddWithValue("company", company.CompanyId);
            command.Parameters.AddWithValue("adminRole", company.AdminRoleId);
            rows.Append(table).Append(": ").AppendLine((string)(await command.ExecuteScalarAsync())!);
        }

        return rows.ToString();
    }

    /// <summary>The company id and the id of every row the company owns.</summary>
    private async Task<HashSet<Guid>> IdsOfAsync(Records company)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        HashSet<Guid> ids = [company.CompanyId, company.AdminRoleId, company.LogoFileId];
        var withId = new List<string>();
        foreach (var table in await TenantTablesAsync(connection))
        {
            await using var column = new NpgsqlCommand(
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @table AND column_name = 'id' AND data_type = 'uuid'", connection);
            column.Parameters.AddWithValue("table", table);
            if ((long)(await column.ExecuteScalarAsync())! > 0)
            {
                withId.Add(table);
            }
        }

        foreach (var table in withId)
        {
            await using var command = new NpgsqlCommand($"SELECT id FROM \"{table}\" WHERE company_id = @company", connection);
            command.Parameters.AddWithValue("company", company.CompanyId);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                ids.Add(reader.GetGuid(0));
            }
        }

        return ids;
    }

    /// <summary>
    /// Every uuid a query string or a request body takes, as <c>METHOD path query:name</c> or <c>body:property</c>, read from the
    /// OpenAPI document of the production composition.
    /// </summary>
    private static async Task<HashSet<string>> QueryAndBodyIdsAsync()
    {
        await using var factory = new ApiFactory("Host=127.0.0.1;Port=1;Database=none;Username=none", withTestModel: false);
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var found = new HashSet<string>();
        foreach (var path in document.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                var name = $"{operation.Name.ToUpperInvariant()} {path.Name}";
                if (operation.Value.TryGetProperty("parameters", out var parameters))
                {
                    foreach (var parameter in parameters.EnumerateArray().Where(p => p.GetProperty("in").GetString() == "query"))
                    {
                        if (HasUuid(document, parameter.GetProperty("schema")))
                        {
                            found.Add($"{name} query:{parameter.GetProperty("name").GetString()}");
                        }
                    }
                }

                if (operation.Value.TryGetProperty("requestBody", out var body))
                {
                    foreach (var media in body.GetProperty("content").EnumerateObject())
                    {
                        foreach (var property in UuidProperties(document, media.Value.GetProperty("schema"), string.Empty))
                        {
                            found.Add($"{name} body:{property}");
                        }
                    }
                }
            }
        }

        return found;
    }

    private static JsonElement Resolve(JsonElement document, JsonElement schema)
    {
        while (schema.TryGetProperty("$ref", out var reference))
        {
            schema = reference.GetString()!.TrimStart('#', '/').Split('/').Aggregate(document, (current, part) => current.GetProperty(part));
        }

        return schema;
    }

    /// <summary>The schema itself or what it is made of (array items, alternatives) is a uuid.</summary>
    private static bool HasUuid(JsonElement document, JsonElement schema)
    {
        schema = Resolve(document, schema);
        return (schema.TryGetProperty("format", out var format) && format.GetString() == "uuid")
            || (schema.TryGetProperty("items", out var items) && HasUuid(document, items))
            || Parts(schema).Any(part => HasUuid(document, part));
    }

    private static IEnumerable<string> UuidProperties(JsonElement document, JsonElement schema, string prefix)
    {
        schema = Resolve(document, schema);
        if (schema.TryGetProperty("items", out var items))
        {
            foreach (var nested in UuidProperties(document, items, prefix))
            {
                yield return nested;
            }
        }

        foreach (var nested in Parts(schema).SelectMany(part => UuidProperties(document, part, prefix)))
        {
            yield return nested;
        }

        if (!schema.TryGetProperty("properties", out var properties))
        {
            yield break;
        }

        foreach (var property in properties.EnumerateObject())
        {
            if (HasUuid(document, property.Value))
            {
                yield return prefix + property.Name;
            }
            else
            {
                foreach (var nested in UuidProperties(document, property.Value, prefix + property.Name + "."))
                {
                    yield return nested;
                }
            }
        }
    }

    private static IEnumerable<JsonElement> Parts(JsonElement schema) =>
        new[] { "allOf", "oneOf", "anyOf" }.SelectMany(key => schema.TryGetProperty(key, out var parts) ? parts.EnumerateArray() : Enumerable.Empty<JsonElement>());

    private sealed record Records(Guid CompanyId, Guid AdminId, Guid AdminRoleId, Guid LogoFileId, Guid RoleId, Guid FileId, Guid StaffId, Guid SessionId, Guid PlanId, Guid NotificationId, Guid InvoiceId, Guid AnnouncementId, Guid CategoryId, Guid OffboardingId, Guid UnitId, Guid BaseUnitId, Guid ConversionId, Guid OwnCategoryId, Guid SubCategoryId, Guid BrandId, Guid SupplierId, Guid ImportJobId, Guid ImportRowId, Guid ProductId, Guid ProductImageFileId)
    {
        /// <summary>The product's stock item, held in batches.</summary>
        public Guid StockItemId { get; init; }

        public Guid BatchId { get; init; }

        /// <summary>A raw material's stock item, held in lots.</summary>
        public Guid LotItemId { get; init; }

        public Guid ApprovalId { get; init; }

        public Guid RawMaterialId { get; init; }

        public Guid PackingItemId { get; init; }

        public Guid PackingStockItemId { get; init; }

        public Guid LabelId { get; init; }

        public Guid LabelStockItemId { get; init; }

        public Guid DesignFileId { get; init; }

        public Guid AlertId { get; init; }

        public Guid PurchaseOrderId { get; init; }

        public Guid ReceivedOrderId { get; init; }

        public Guid ReceivedOrderLineId { get; init; }

        public Guid GoodsReceiptId { get; init; }

        public Guid ReceiptPhotoFileId { get; init; }

        public Guid SparePhotoFileId { get; init; }

        public Guid GoodsReceiptLineId { get; init; }

        public Guid PurchaseBillId { get; init; }

        public Guid PurchaseBillLineId { get; init; }

        public Guid SupplierPaymentId { get; init; }

        public Guid DebitNoteId { get; init; }

        public Guid BillFileId { get; init; }

        public Guid SpareBillFileId { get; init; }

        public Guid LowStockAlertId { get; init; }

        public Guid CustomerId { get; init; }

        public Guid SalesInvoiceId { get; init; }

        public Guid OpenInvoiceId { get; init; }

        public Guid CustomerReceiptId { get; init; }

        public Guid ReturnInvoiceId { get; init; }

        public Guid ReturnInvoiceLineId { get; init; }

        public Guid CreditNoteId { get; init; }

        public Guid DeliveryChallanId { get; init; }

        public Guid DeliveryChallanLineId { get; init; }

        public Guid SyncClientId { get; init; }

        public Guid ShareLinkId { get; init; }
    }

    private sealed record World(Records A, Records B, HttpClient Platform, HttpClient AdminA, HttpClient AdminB, HttpClient ActingAsA)
    {
        public IEnumerable<(string Name, HttpClient Client, bool ActingAs)> CallersOfA =>
            [("Admin of A", AdminA, false), ("Login as A", ActingAsA, true)];
    }

    private sealed record RouteCase(string Method, string Path, bool IsPlatform, bool RefusesImpersonation)
    {
        public string Key => $"{Method} {Path}";

        /// <summary>The route with every parameter naming the company's record, and its body.</summary>
        public HttpRequestMessage Request(Records company)
        {
            var url = System.Text.RegularExpressions.Regex.Replace(Path, @"\{\w+\}", match => RouteIds[UpTo(Path, match.Value[1..^1])](company).ToString())
                + RouteQueries.GetValueOrDefault(Key, string.Empty);
            var request = new HttpRequestMessage(new HttpMethod(Method), url);
            // Required on payments, accepted on other creates.
            if (Method == "POST")
            {
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            }

            if (RouteBodies.TryGetValue(Key, out var body))
            {
                request.Content = JsonContent.Create(body(company));
            }

            return request;
        }
    }

    private sealed record ForeignId(HttpStatusCode Expected, Func<HttpClient, Records, Records, Task<HttpRequestMessage>> Request)
    {
        /// <summary>An own-account route: a 'login as' token is refused before the body is read.</summary>
        public bool RefusedWhenActingAs { get; init; }

        /// <summary>The field is refused for every id until a later batch, so no request of the company itself can succeed.</summary>
        public bool NoControl { get; init; }
    }
}
