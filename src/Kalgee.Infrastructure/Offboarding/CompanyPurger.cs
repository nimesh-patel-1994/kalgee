using Kalgee.Application.Files;
using Kalgee.Application.Platform.Offboarding;
using Kalgee.Application.Secrets;

using Microsoft.Extensions.Configuration;

using Npgsql;

using NpgsqlTypes;

namespace Kalgee.Infrastructure.Offboarding;

/// <summary>
/// The only code that signs in with <c>ConnectionStrings:Purge</c>. Everything happens in one transaction that holds the lock of the
/// request row, and every delete is limited to the company of that row (TS-011 step 8). Kept: the request, platform audit entries,
/// invoices, payments, the subscriptions the invoices refer to, and the bare company row.
/// </summary>
public sealed class CompanyPurger : ICompanyPurger
{
    /// <summary>In the order the foreign keys allow. Deleting the users also removes their reset tokens and dismissals.</summary>
    private static readonly string[] Deletes =
    [
        "delete from notifications where company_id = @company",
        "delete from notification_preferences where company_id = @company",
        "delete from usage_counters where company_id = @company",
        "delete from idempotency_keys where company_id = @company",
        "delete from import_rows where company_id = @company",
        "delete from import_jobs where company_id = @company",
        // The rate changes point at products, and the products at units, categories and brands.
        "delete from tax_rate_changes where company_id = @company",
        "delete from product_images where company_id = @company",
        "delete from product_compliance where company_id = @company",
        // The ledger and the adjustments point at the holdings and the stock rows; the adjustments at their approval requests.
        // The purchase orders point at alerts, approval requests, stock rows and suppliers.
        // shortcut(BE-071): the company's number counters in document_sequences (company id and a number) stay, as the purge
        // role has no rights on that shared table; upgrade when the counters get their own tenant table.
        "delete from payment_allocations where company_id = @company",
        "delete from supplier_payments where company_id = @company",
        "delete from debit_note_lines where company_id = @company",
        "delete from debit_notes where company_id = @company",
        "delete from purchase_bill_lines where company_id = @company",
        "delete from purchase_bills where company_id = @company",
        "delete from goods_receipt_photos where company_id = @company",
        "delete from goods_receipt_lines where company_id = @company",
        "delete from goods_receipts where company_id = @company",
        "delete from purchase_order_lines where company_id = @company",
        "delete from purchase_orders where company_id = @company",
        // The sales invoices point at customers, products, stock rows and batches.
        "delete from invoice_share_links where company_id = @company",
        "delete from receipt_allocations where company_id = @company",
        "delete from customer_receipts where company_id = @company",
        "delete from credit_note_lines where company_id = @company",
        "delete from credit_notes where company_id = @company",
        "delete from sales_invoice_charges where company_id = @company",
        "delete from sales_invoice_lines where company_id = @company",
        "delete from sales_invoices where company_id = @company",
        // The challan lines are pointed at by invoice lines, the challans by invoices: after them.
        "delete from delivery_challan_lines where company_id = @company",
        "delete from delivery_challans where company_id = @company",
        "delete from customers where company_id = @company",
        "delete from alerts where company_id = @company",
        "delete from price_history where company_id = @company",
        "delete from stock_movements where company_id = @company",
        "delete from stock_adjustments where company_id = @company",
        "delete from approval_requests where company_id = @company",
        "delete from inventory_lots where company_id = @company",
        "delete from stock_batches where company_id = @company",
        "delete from stock_items where company_id = @company",
        // The labels point at products and files, the raw materials at categories and suppliers, all three at units.
        "delete from labels where company_id = @company",
        "delete from raw_materials where company_id = @company",
        "delete from packing_items where company_id = @company",
        "delete from products where company_id = @company",
        "delete from unit_conversions where company_id = @company",
        "delete from units where company_id = @company",
        "delete from categories where company_id = @company",
        "delete from brands where company_id = @company",
        "delete from suppliers where company_id = @company",
        "delete from company_tax_defaults where company_id = @company",
        "delete from company_settings where company_id = @company",
        "delete from master_configuration where company_id = @company",
        // The company's secrets: the scope is built here from the company id; platform secrets have another scope.
        "delete from secret_values where scope = @scope",
        "delete from user_roles where company_id = @company",
        "delete from role_permissions where company_id = @company",
        "delete from roles where company_id = @company",
        "delete from user_sessions where company_id = @company",
        "delete from users where company_id = @company",
        "delete from company_status_history where company_id = @company",
        // Platform audit entries stay (TS-011): the trail of the billing records and everything the Super Admin did.
        """
        delete from audit_log where company_id = @company
            and actor_role_kind <> 'super_admin' and entity_type not in ('subscriptionInvoice', 'subscriptionPayment')
        """,
        "delete from subscription_events where company_id = @company",
        """
        delete from subscriptions s where s.company_id = @company
            and not exists (select 1 from subscription_invoices i where i.subscription_id = s.id)
        """,
    ];

    private readonly IConfiguration _configuration;

    public CompanyPurger(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task<bool> PurgeAsync(Guid requestId, DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("Purge");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Purge' is not configured (set ConnectionStrings__Purge to the kalgee_purge role).");
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        Guid companyId;
        await using (var due = Command(
            "select company_id from offboarding_requests where id = @request and status = 'exported' and retention_until < @today for update"))
        {
            due.Parameters.AddWithValue("request", requestId);
            due.Parameters.AddWithValue("today", today);
            if (await due.ExecuteScalarAsync(cancellationToken) is not Guid found)
            {
                return false;
            }

            companyId = found;
        }

        foreach (var sql in Deletes)
        {
            await RunAsync(sql);
        }

        // The logo is a platform file: it goes when no other company and no user shows it.
        object? logo;
        await using (var read = Command("select logo_file_id from companies where id = @company"))
        {
            read.Parameters.AddWithValue("company", companyId);
            logo = await read.ExecuteScalarAsync(cancellationToken);
        }

        await RunAsync(
            """
            update companies set address_line1 = '', address_line2 = null, city = '', pincode = '100000', contact_email = '',
                contact_phone = '', logo_file_id = null, deleted_at = coalesce(deleted_at, @now), purged_at = @now, updated_at = @now
            where id = @company
            """);

        var keys = new List<string>();
        await using (var files = Command(
            """
            delete from files f where f.company_id = @company
                or (f.id = @logo and f.company_id is null
                    and not exists (select 1 from companies c where c.logo_file_id = f.id)
                    and not exists (select 1 from users u where u.photo_file_id = f.id))
            returning f.storage_key, f.has_renditions
            """))
        {
            files.Parameters.AddWithValue("company", companyId);
            files.Parameters.Add(new NpgsqlParameter("logo", NpgsqlDbType.Uuid) { Value = logo ?? DBNull.Value });
            await using var reader = await files.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var key = reader.GetString(0);
                keys.Add(key);
                if (reader.GetBoolean(1))
                {
                    keys.AddRange(ImageRenditionService.RenditionKeys(key));
                }
            }
        }

        // The exports of every request of the company, earlier cancelled ones included.
        await using (var requests = Command("select id from offboarding_requests where company_id = @company"))
        {
            requests.Parameters.AddWithValue("company", companyId);
            await using var reader = await requests.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                keys.Add(OffboardingFiles.ExportKey(reader.GetGuid(0)));
            }
        }

        await using (var done = Command(
            """
            update offboarding_requests set status = 'deleted', deleted_at = @now, updated_at = @now, export_file_key = null,
                pending_file_keys = @keys
            where id = @request
            """))
        {
            done.Parameters.AddWithValue("request", requestId);
            done.Parameters.AddWithValue("now", now.ToUniversalTime());
            done.Parameters.AddWithValue("keys", keys.ToArray());
            await done.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;

        // Every statement is a constant of this class; the values are parameters.
#pragma warning disable CA2100
        NpgsqlCommand Command(string sql) => new(sql, connection, transaction);
#pragma warning restore CA2100

        async Task RunAsync(string sql)
        {
            await using var command = Command(sql);
            command.Parameters.AddWithValue("company", companyId);
            command.Parameters.AddWithValue("now", now.ToUniversalTime());
            command.Parameters.AddWithValue("scope", SecretScopes.Company(companyId));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
