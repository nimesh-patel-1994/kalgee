using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;

using Kalgee.Application.Alerts;
using Kalgee.Application.Files;
using Kalgee.Application.Platform.Offboarding;
using Kalgee.Application.Secrets;
using Kalgee.Infrastructure.Jobs;
using Kalgee.Infrastructure.Offboarding;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>Offboarding covers the tables and secrets of the company setup (TS-012 step 11, BE-T-148). Test data only.</summary>
[Trait("Batch", "WB-1.3.1")]
[Trait("Batch", "WB-1.3.2")]
[Trait("Batch", "WB-1.3.3")]
[Trait("Batch", "WB-1.4.1")]
[Trait("Batch", "WB-1.4.2")]
[Trait("Batch", "WB-1.4.3")]
[Trait("Batch", "WB-2.1.4")]
[Trait("Batch", "WB-2.2.1")]
[Trait("Batch", "WB-2.2.3")]
[Trait("Batch", "WB-2.2.4")]
[Trait("Scenario", "BE-T-148")]
public sealed class CompanySetupOffboardingTests : CompanyTestBase
{
    private const string Requests = "/v1/platform/offboarding-requests";
    private const string AccountNumber = "000987654321";
    private const string ApiKey = "dummy-company-key-987"; // secret-scan:ignore (dummy)

    /// <summary>Tables with a company that are left out of the export: the record of the offboarding itself, and share token hashes.</summary>
    private static readonly string[] LeftOut = ["offboarding_requests", "invoice_share_links"];

    private static readonly string[] NewTables =
        ["company_settings", "master_configuration", "units", "unit_conversions", "categories", "brands", "suppliers", "company_tax_defaults",
        "tax_rate_changes", "import_jobs", "import_rows", "products", "product_images", "product_compliance", "stock_items",
        "inventory_lots", "stock_batches", "stock_movements", "stock_adjustments", "approval_requests",
        "raw_materials", "packing_items", "labels", "price_history", "alerts", "purchase_orders", "purchase_order_lines",
        "goods_receipts", "goods_receipt_lines", "purchase_bills", "purchase_bill_lines", "debit_notes", "debit_note_lines", "supplier_payments",
        "payment_allocations", "customers", "sales_invoices", "sales_invoice_lines", "sales_invoice_charges", "customer_receipts", "receipt_allocations",
        "credit_notes", "credit_note_lines", "delivery_challans", "delivery_challan_lines"];

    private readonly string _masterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public CompanySetupOffboardingTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = _masterKey;
    }

    [Fact]
    public async Task ExportHoldsTheSetupWithoutSecrets_AndThePurgeRemovesItWithTheSecrets_OfThatCompanyOnly()
    {
        await SeedAsync(await AsAsync(AshaId), CompanyA);
        await SeedAsync(await AsAsync(ChitraId), CompanyB);
        var platformScope = SecretScopes.Platform;
        await InScopeAsync(async services =>
        {
            await services.GetRequiredService<ISecretStore>().SetAsync(platformScope, "smtp.password", "dummy-value-123", CancellationToken.None); // secret-scan:ignore (dummy)
            await services.GetRequiredService<TestDbContext>().SaveChangesAsync();
        });
        var otherBefore = await RowsOfAsync(CompanyB);
        var platform = await AsAsync(SuperAdminId);
        var name = (await GetCompanyAsync(platform, CompanyA)).GetProperty("name").GetString();
        var requestId = (await ExpectAsync(
                platform.PostAsJsonAsync($"{Platform}/{CompanyA}/offboarding", new { confirmName = name, reason = "The customer is leaving", retentionDays = 30 }),
                HttpStatusCode.Created))
            .GetProperty("id").GetGuid();

        await RunAsync(OffboardingExportJob.JobName);

        var tenantTables = await ListAsync(
            "select table_name::text from information_schema.columns where table_schema = 'public' and column_name = 'company_id' and table_name <> 'widgets'");
        Assert.Empty(tenantTables.Except(CompanyExportReader.Tables.Select(t => t.Table)).Except(LeftOut));
        using (var zip = new ZipArchive(new MemoryStream(await platform.GetByteArrayAsync($"{Requests}/{requestId}/export"))))
        {
            var csv = zip.Entries.Where(e => e.Name.EndsWith(".csv", StringComparison.Ordinal)).ToDictionary(e => e.Name, Read);
            Assert.All(NewTables, table => Assert.Contains(CompanyA.ToString(), csv[table + ".csv"], StringComparison.Ordinal));
            var all = string.Concat(csv.Values);
            Assert.DoesNotContain(AccountNumber, all, StringComparison.Ordinal);
            Assert.DoesNotContain(ApiKey, all, StringComparison.Ordinal);
            Assert.DoesNotContain("secret_values.csv", csv.Keys);
            Assert.DoesNotContain(CompanyB.ToString(), all, StringComparison.Ordinal);
        }

        // The 160 and 800 wide versions of the product image are blobs of their own: they must be there now and gone after the purge.
        var renditions = (await ListAsync($"select storage_key from files where company_id = '{CompanyA}' and has_renditions"))
            .SelectMany(key => ImageRenditionService.RenditionKeys(key).Select(k => Path.Combine(Factory.StorageRoot, k))).ToList();
        Assert.Equal(2, renditions.Count);
        Assert.All(renditions, path => Assert.True(File.Exists(path), path));

        Factory.Clock.UtcNow += TimeSpan.FromDays(31);
        await RunAsync(OffboardingDeletionJob.JobName);
        Assert.All(renditions, path => Assert.False(File.Exists(path), path));

        // Share links are not exported (hashes only) but are purged.
        foreach (var table in NewTables.Append("invoice_share_links"))
        {
            Assert.Equal(["0"], await ListAsync($"select count(*)::text from {table} where company_id = '{CompanyA}'"));
        }

        Assert.Equal(["0"], await ListAsync($"select count(*)::text from secret_values where scope = '{SecretScopes.Company(CompanyA)}'"));
        Assert.Equal(["1"], await ListAsync($"select count(*)::text from secret_values where scope = '{platformScope}'"));
        Assert.Equal(otherBefore, await RowsOfAsync(CompanyB));
    }

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    /// <summary>A row in every new table and the secrets (bank number and a key), made through the API.</summary>
    private async Task SeedAsync(HttpClient admin, Guid companyId)
    {
        await ExpectAsync(admin.PatchAsJsonAsync("/v1/company/settings", new { version = 0, bankAccountNumber = AccountNumber }), HttpStatusCode.OK);
        await ExpectAsync(
            admin.PutAsJsonAsync("/v1/company/master-configuration/whatsapp", new { enabled = true, version = 0, secrets = new[] { new { name = "apiKey", value = ApiKey } } }),
            HttpStatusCode.OK);
        var box = await CreateAsync(admin, "/v1/units", new { code = "box", name = "Box", decimals = 0 });
        var pcs = await CreateAsync(admin, "/v1/units", new { code = "pcs", name = "Pieces", decimals = 0 });
        await CreateAsync(admin, "/v1/unit-conversions", new { fromUnitId = box, toUnitId = pcs, factor = 12 });
        // A parent and a child, so that the purge meets the reference between them.
        var category = await CreateAsync(admin, "/v1/categories", new { name = "Tools", profileCode = "other" });
        await CreateAsync(admin, "/v1/categories", new { name = "Drills", profileCode = "other", parentId = category });
        await CreateAsync(admin, "/v1/brands", new { name = "Sample Brand" });
        var supplierId = await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Supplier", stateCode = "24" });
        await ExpectAsync(
            admin.PutAsJsonAsync("/v1/company/tax-defaults", new { cgstRate = 9, sgstRate = 9, igstRate = 18, pricesIncludeTax = false, version = 0 }),
            HttpStatusCode.OK);
        // A product with an image: its rows, the links to the file and the stock row are exported and purged.
        var productId = await CreateAsync(
            admin, "/v1/products",
            new { name = "Sample Product", sku = "OFF-1", categoryId = category, unitId = pcs, mrp = 100, sellingPrice = 95, hsnCode = "2106", taxType = "taxable", taxOnDefault = true });
        using var photo = Upload(TestImages.Noise(40, 40), "photo.png", "product-image");
        var fileId = (await ExpectAsync(admin.PostAsync("/v1/files", photo), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var version = (await ExpectAsync(admin.GetAsync($"/v1/products/{productId}"), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        await ExpectAsync(admin.PutAsJsonAsync($"/v1/products/{productId}/images", new { fileIds = new[] { fileId }, version }), HttpStatusCode.OK);
        using var upload = new HttpRequestMessage(HttpMethod.Post, "/v1/imports/brands")
        {
            Content = new MultipartFormDataContent { { new ByteArrayContent("name\r\nImported Brand"u8.ToArray()), "file", "brands.csv" } },
        };
        upload.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(admin.SendAsync(upload), HttpStatusCode.Created);

        // Stock (WB-1.4.2): a batch and a lot with their ledger rows, and a staff adjustment waiting for approval.
        var stockItemId = (await ExpectAsync(admin.GetAsync($"/v1/products/{productId}"), HttpStatusCode.OK)).GetProperty("stockItemId").GetGuid();
        await CreateStockAsync(admin, new { stockItemId, lines = new[] { new { quantity = 100, unitCost = 100, expiryDate = "2030-12-31" } } });
        // Stock masters (WB-1.4.3): one of each, a priced stock-in, and an alert of the daily job.
        var rawMaterialId = await CreateAsync(admin, "/v1/raw-materials", new { code = "RM-1", name = "Sample Material", unitId = pcs, categoryId = category, defaultSupplierId = supplierId });
        var rawItemId = (await ExpectAsync(admin.GetAsync("/v1/raw-materials"), HttpStatusCode.OK)).GetProperty("items")[0].GetProperty("stockItemId").GetGuid();
        Assert.NotEqual(Guid.Empty, rawMaterialId);
        await CreateStockAsync(admin, new { stockItemId = rawItemId, lines = new[] { new { quantity = 10, unitCost = 5, supplierId } } });
        await CreateAsync(admin, "/v1/packing-items", new { name = "Sample Box", kind = "box", unitId = pcs });
        using var design = Upload("%PDF-1.7 sample"u8.ToArray(), "design.pdf", "label-design");
        var designId = (await ExpectAsync(admin.PostAsync("/v1/files", design), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await CreateAsync(admin, "/v1/labels", new { name = "Sample Label", productId, size = "1 kg", language = "English", unitId = pcs, designFileId = designId });
        var rawItem = await ExpectAsync(admin.GetAsync($"/v1/stock/items/{rawItemId}"), HttpStatusCode.OK);
        await ExpectAsync(
            admin.PutAsJsonAsync($"/v1/stock/items/{rawItemId}/thresholds", new { minStockQty = 20, reorderQty = 20, version = rawItem.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);
        await RunAsync(StockAlertJob.JobName);
        await PurchaseAsync(admin, supplierId, rawItemId);
        var customerId = await CreateAsync(admin, "/v1/customers", new { name = "Sample Customer", stateCode = "24" });
        var salesInvoiceId = await CreateAsync(admin, "/v1/sales-invoices", new
        {
            billType = "cash",
            customerId,
            lines = new[] { new { productId, quantity = 1, rate = 50 } },
            charges = new[] { new { label = "Packing", amount = 1, igstRate = 0 } },
        });
        await ExpectAsync(admin.PostAsJsonAsync($"/v1/sales-invoices/{salesInvoiceId}/share-links", new { channel = "link" }), HttpStatusCode.Created);
        // A return of the sale and a challan, which the purge removes before the invoice and the stock (WB-2.2.4).
        var saleLineId = (await ExpectAsync(admin.GetAsync($"/v1/sales-invoices/{salesInvoiceId}"), HttpStatusCode.OK)).GetProperty("lines")[0].GetProperty("id").GetGuid();
        await CreateAsync(admin, "/v1/credit-notes", new { salesInvoiceId, reason = "Customer returned it", lines = new[] { new { salesInvoiceLineId = saleLineId, quantity = 1 } } });
        await CreateAsync(admin, "/v1/delivery-challans", new { purpose = "exhibition", consigneeName = "Sample Fair", lines = new[] { new { productId, quantity = 1 } } });

        var role = await AddRoleAsync(companyId, "Stock clerk", "stock:view", "stock:edit");
        var clerk = await AsAsync(await AddStaffAsync(companyId, $"Clerk {companyId:N}", role));
        using var adjustment = new HttpRequestMessage(HttpMethod.Post, "/v1/stock/adjustments")
        {
            Content = JsonContent.Create(new { stockItemId, direction = "reduce", quantity = 60, reason = "Damaged in store" }),
        };
        adjustment.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(clerk.SendAsync(adjustment), HttpStatusCode.Accepted);
    }

    /// <summary>An approved purchase order, a goods receipt of it, the supplier's bill with its file, a payment on it and a return.</summary>
    private static async Task PurchaseAsync(HttpClient admin, Guid supplierId, Guid stockItemId)
    {
        var orderId = await CreateAsync(admin, "/v1/purchase-orders", new { supplierId, lines = new[] { new { stockItemId, quantity = 1, rate = 10, igstRate = 0 } } });
        var order = await ExpectAsync(admin.GetAsync($"/v1/purchase-orders/{orderId}"), HttpStatusCode.OK);
        using var submit = new HttpRequestMessage(HttpMethod.Post, $"/v1/purchase-orders/{orderId}/submit")
        {
            Content = JsonContent.Create(new { version = order.GetProperty("version").GetInt64() }),
        };
        submit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(admin.SendAsync(submit), HttpStatusCode.OK);
        var receiptId = await CreateAsync(
            admin,
            "/v1/goods-receipts",
            new { purchaseOrderId = orderId, lines = new[] { new { purchaseOrderLineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 1 } } });
        var receipt = await ExpectAsync(admin.GetAsync($"/v1/goods-receipts/{receiptId}"), HttpStatusCode.OK);
        using var file = Upload("%PDF-1.7 sample"u8.ToArray(), "bill.pdf", "purchase-bill");
        var fileId = (await ExpectAsync(admin.PostAsync("/v1/files", file), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var billId = await CreateAsync(admin, "/v1/purchase-bills", new
        {
            supplierId,
            supplierBillNumber = "S-1",
            billDate = "2026-01-05",
            goodsReceiptId = receiptId,
            attachmentFileId = fileId,
            lines = new[] { new { goodsReceiptLineId = receipt.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 1, rate = 11, igstRate = 0 } },
        });
        await CreateAsync(admin, "/v1/supplier-payments", new { supplierId, amount = 4, mode = "cash", allocations = new[] { new { purchaseBillId = billId, amount = 4 } } });
        var billLineId = (await ExpectAsync(admin.GetAsync($"/v1/purchase-bills/{billId}"), HttpStatusCode.OK)).GetProperty("lines")[0].GetProperty("id").GetGuid();
        await CreateAsync(admin, "/v1/debit-notes", new { purchaseBillId = billId, reason = "Damaged goods", lines = new[] { new { purchaseBillLineId = billLineId, quantity = 1 } } });
    }

    private static async Task CreateStockAsync(HttpClient client, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/stock/opening") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(client.SendAsync(request), HttpStatusCode.Created);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return (await ExpectAsync(client.SendAsync(request), HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private async Task RunAsync(string job) =>
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(job, CancellationToken.None));

    /// <summary>The rows of the company in the new tables and in its secret scope, as text.</summary>
    private async Task<List<string>> RowsOfAsync(Guid companyId)
    {
        var rows = await ListAsync($"select t::text from secret_values t where scope = '{SecretScopes.Company(companyId)}' order by 1");
        foreach (var table in NewTables)
        {
            rows.AddRange(await ListAsync($"select t::text from {table} t where company_id = '{companyId}' order by 1"));
        }

        Assert.NotEmpty(rows);
        return rows;
    }

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
