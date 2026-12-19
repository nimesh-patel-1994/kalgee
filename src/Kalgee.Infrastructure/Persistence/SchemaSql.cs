namespace Kalgee.Infrastructure.Persistence;

/// <summary>
/// Database objects the EF model cannot describe. The migration runs them; test databases built from the model run
/// <see cref="Create"/> as well. Change them only together with a new migration.
/// </summary>
public static class SchemaSql
{
    /// <summary>
    /// <c>audit_log</c> is append-only: UPDATE, DELETE and TRUNCATE raise, with no session bypass.
    /// <see cref="AuditPurgeDelete"/> later lets the purge role, and only it, delete.
    /// </summary>
    public const string AuditAppendOnly = """
        create or replace function kalgee_audit_log_append_only() returns trigger language plpgsql as $$
        begin
            raise exception 'audit_log is append-only';
        end
        $$;
        create trigger trg_audit_log_append_only before update or delete on audit_log
            for each row execute function kalgee_audit_log_append_only();
        create trigger trg_audit_log_no_truncate before truncate on audit_log
            for each statement execute function kalgee_audit_log_append_only();
        """;

    /// <summary>Role names are unique without regard to case (expression indexes).</summary>
    public const string RoleNameIndexes = """
        create unique index ux_roles_company_name on roles (company_id, lower(name));
        create unique index ux_admin_roles_name on admin_roles (lower(name));
        """;

    /// <summary>
    /// Plan names are unique without regard to case (expression index). Not part of <see cref="Create"/>: an earlier migration
    /// runs that list, before the table exists.
    /// </summary>
    public const string PlanNameIndex = "create unique index ux_plans_name on plans (lower(name));";

    /// <summary>
    /// The grants of the subscription tables, after <see cref="LeastPrivilege"/>: the history is append-only for the application
    /// role, and the purge role may read and delete the two tenant tables.
    /// </summary>
    public const string SubscriptionGrants = """
        revoke update, delete, truncate on subscription_events from kalgee_app;
        grant select, delete on subscriptions, subscription_events to kalgee_purge;
        """;

    /// <summary>
    /// Rights of the two login roles of <c>ops/db/roles.sql</c> (SEC-BE-009, TS-021). The application role works with data only;
    /// tables created later by the owner get the same rights by default, so an append-only table has to revoke again in its own
    /// migration. The purge role may read and delete tenant tables; a later tenant table has to be granted to it by its migration.
    /// </summary>
    public const string LeastPrivilege = """
        revoke create on schema public from public;
        grant usage on schema public to kalgee_app, kalgee_purge;
        grant select, insert, update, delete on all tables in schema public to kalgee_app;
        grant usage, select on all sequences in schema public to kalgee_app;
        alter default privileges in schema public grant select, insert, update, delete on tables to kalgee_app;
        alter default privileges in schema public grant usage, select on sequences to kalgee_app;
        revoke update, delete, truncate on audit_log from kalgee_app;
        do $$
        begin
            if to_regclass('public."__EFMigrationsHistory"') is not null then
                revoke all on "__EFMigrationsHistory" from kalgee_app;
            end if;
        end
        $$;
        grant select, delete on audit_log, company_status_history, files, idempotency_keys, role_permissions, roles, user_roles,
            user_sessions, users to kalgee_purge;
        """;

    /// <summary>The purge role may read and delete the usage counters, a tenant table.</summary>
    public const string UsageCounterGrants = "grant select, delete on usage_counters to kalgee_purge;";

    /// <summary>The same for the two notification tables.</summary>
    public const string NotificationGrants = "grant select, delete on notifications, notification_preferences to kalgee_purge;";

    /// <summary>
    /// Invoices and their number series are never deleted by the application role. The purge role may only read the invoices, which
    /// are kept when a company is deleted (TS-011 step 8).
    /// </summary>
    public const string BillingGrants = """
        revoke delete, truncate on subscription_invoices, document_sequences from kalgee_app;
        grant select on subscription_invoices to kalgee_purge;
        """;

    /// <summary>The same for the payments.</summary>
    public const string PaymentGrants = """
        revoke delete, truncate on subscription_payments from kalgee_app;
        grant select on subscription_payments to kalgee_purge;
        """;

    /// <summary>The order of the payment history (expression index): an unpaid online order sorts by when it was made.</summary>
    public const string PaymentHistoryIndex =
        "create index ix_subscription_payments_company_history on subscription_payments (company_id, (coalesce(paid_at, created_at)) desc, created_at desc, id desc);";

    /// <summary>
    /// Secrets are replaced, never removed, by the application role; the record of webhook events, which stops a replay, is only
    /// added to. Neither table has a company column; the purge role gets the company secrets by <see cref="CompanySetupGrants"/>.
    /// </summary>
    public const string OnlinePaymentGrants = """
        revoke delete, truncate on secret_values from kalgee_app;
        revoke update, delete, truncate on webhook_events from kalgee_app;
        """;

    /// <summary>
    /// Global category names are unique under their parent without regard to case, the top level included (expression index). Not
    /// part of <see cref="Create"/>, for the reason of <see cref="PlanNameIndex"/>.
    /// </summary>
    public const string GlobalCategoryNameIndex =
        "create unique index ux_global_categories_parent_name on global_categories (parent_id, lower(name)) nulls not distinct;";

    /// <summary>
    /// The application role never removes an announcement, only adds dismissals and only reads the compliance profiles. None of
    /// these tables holds a company, so the purge role gets nothing; the dismissals of a user go with the user.
    /// </summary>
    public const string PlatformAdministrationGrants = """
        revoke delete, truncate on announcements from kalgee_app;
        revoke update, delete, truncate on announcement_dismissals from kalgee_app;
        revoke insert, update, delete, truncate on compliance_profiles from kalgee_app;
        """;

    /// <summary>
    /// Offboarding (TS-011 step 8): the one exception to the append-only audit trail is a DELETE by the purge role. UPDATE and
    /// TRUNCATE still raise for everyone, and DELETE for every other role, the owner included.
    /// </summary>
    public const string AuditPurgeDelete = """
        create or replace function kalgee_audit_log_append_only() returns trigger language plpgsql as $$
        begin
            if tg_op = 'DELETE' and current_user = 'kalgee_purge' then
                return old;
            end if;
            raise exception 'audit_log is append-only';
        end
        $$;
        """;

    /// <summary>
    /// Offboarding requests are a record the application role never removes. The purge role empties the bare company row and marks
    /// the request deleted in the same transaction; it may change nothing else.
    /// </summary>
    public const string OffboardingGrants = """
        revoke delete, truncate on offboarding_requests from kalgee_app;
        grant select on companies, offboarding_requests to kalgee_purge;
        grant update (address_line1, address_line2, city, pincode, contact_email, contact_phone, logo_file_id, deleted_at, purged_at,
            updated_at) on companies to kalgee_purge;
        grant update (status, deleted_at, updated_at, export_file_key, pending_file_keys) on offboarding_requests to kalgee_purge;
        """;

    /// <summary>Takes back <see cref="AuditPurgeDelete"/> and the purge role's rights on companies.</summary>
    public const string RevokeOffboarding = """
        revoke select, update on companies from kalgee_purge;
        create or replace function kalgee_audit_log_append_only() returns trigger language plpgsql as $$
        begin
            raise exception 'audit_log is append-only';
        end
        $$;
        """;

    /// <summary>Unit codes are unique in a company without regard to case (expression index).</summary>
    public const string UnitCodeIndex = "create unique index ux_units_company_code on units (company_id, lower(code));";

    /// <summary>
    /// The purge role may read and delete the tenant tables of the company setup, and the secrets, of which it removes those in the
    /// scope of the company (TS-012 step 11).
    /// </summary>
    public const string CompanySetupGrants = "grant select, delete on company_settings, units, unit_conversions, secret_values to kalgee_purge;";

    /// <summary>The column defaults of tech spec 3.6, for writers other than the application, which always sends every column.</summary>
    public const string CompanySettingsDefaults = """
        alter table company_settings alter column invoice_template set default 'standard',
            alter column invoice_prefix set default 'INV', alter column expiry_alert_days set default array[30, 15, 7]::smallint[],
            alter column approval_value set default 5000, alter column rmc_price_basis set default 'average';
        """;

    /// <summary>The column defaults of the Master Configuration, and the purge role's rights on it.</summary>
    public const string MasterConfigurationSchema = """
        alter table master_configuration alter column enabled set default false, alter column settings set default jsonb_build_object();
        grant select, delete on master_configuration to kalgee_purge;
        """;

    /// <summary>Takes back the purge role's rights on the secrets; those on the dropped tables go with the tables.</summary>
    public const string RevokeCompanySecretPurge = "revoke select, delete on secret_values from kalgee_purge;";

    /// <summary>
    /// Category names are unique in a company under their parent, own or global, the top level included; brand and supplier names
    /// are unique in the company; all without regard to case. A GSTIN names one supplier of a company (expression and partial indexes).
    /// </summary>
    public const string CatalogueIndexes = """
        create unique index ux_categories_company_parent_name on categories (company_id, (coalesce(parent_id, global_parent_id)), lower(name))
            nulls not distinct;
        create unique index ux_brands_company_name on brands (company_id, lower(name));
        create unique index ux_suppliers_company_name on suppliers (company_id, lower(name));
        create unique index ux_suppliers_company_gstin on suppliers (company_id, gstin) where gstin is not null;
        """;

    /// <summary>
    /// The tax master is seeded reference data the application role only reads; the purge role may read and delete the new tenant
    /// tables.
    /// </summary>
    public const string CatalogueAndTaxGrants = """
        revoke insert, update, delete, truncate on tax_systems, tax_rates, hsn_codes from kalgee_app;
        grant select, delete on categories, brands, suppliers, company_tax_defaults to kalgee_purge;
        """;

    /// <summary>
    /// Two levels across both category tables: a global category with company categories under it stays top-level, so no
    /// application query reads across companies, and a company category sits only under a top-level global one. The share lock
    /// makes a move and a new company category wait for each other.
    /// </summary>
    public const string CategoryDepthTriggers = """
        create or replace function kalgee_global_category_stays_top() returns trigger language plpgsql as $$
        begin
            if exists (select 1 from categories where global_parent_id = new.id) then
                raise exception 'companies have categories under this global category' using errcode = 'restrict_violation';
            end if;
            return new;
        end
        $$;
        create trigger trg_global_categories_stays_top before update of parent_id on global_categories
            for each row when (old.parent_id is null and new.parent_id is not null)
            execute function kalgee_global_category_stays_top();
        create or replace function kalgee_category_global_parent_is_top() returns trigger language plpgsql as $$
        begin
            perform 1 from global_categories where id = new.global_parent_id and parent_id is null for share;
            if not found then
                raise exception 'the global parent is not a top-level category' using errcode = 'foreign_key_violation';
            end if;
            return new;
        end
        $$;
        create trigger trg_categories_global_parent_is_top before insert or update of global_parent_id on categories
            for each row when (new.global_parent_id is not null)
            execute function kalgee_category_global_parent_is_top();
        """;

    public const string DropCategoryDepthTriggers = """
        drop function if exists kalgee_global_category_stays_top() cascade;
        drop function if exists kalgee_category_global_parent_is_top() cascade;
        """;

    /// <summary>
    /// The rate change history is append-only for the application role (TS-014 step 7); the purge role may read and delete it.
    /// </summary>
    public const string TaxRateChangeGrants = """
        revoke update, delete, truncate on tax_rate_changes from kalgee_app;
        grant select, delete on tax_rate_changes to kalgee_purge;
        """;

    /// <summary>The purge role may read and delete the import jobs and their rows (TS-015).</summary>
    public const string ImportGrants = "grant select, delete on import_jobs, import_rows to kalgee_purge;";

    /// <summary>
    /// SKU and name are searched and ordered without regard to case; a SKU names one product of a company (TS-016, expression indexes).
    /// </summary>
    public const string ProductIndexes = """
        create unique index ux_products_company_sku on products (company_id, lower(sku));
        create index ix_products_company_name on products (company_id, lower(name), id);
        """;

    /// <summary>The purge role may read and delete the product tables (offboarding, TS-011 step 8).</summary>
    public const string ProductGrants = "grant select, delete on products, product_images, product_compliance, stock_items to kalgee_purge;";

    /// <summary>
    /// Purchasing (TS-025): the five new modules are switched on in every existing plan cycle and subscription, and the purge role gets the
    /// new tables.
    /// </summary>
    public const string PurchaseOrders = """
        update plan_cycles set modules = modules || array(select m from unnest(array['purchase_orders', 'goods_receipts', 'purchase_bills', 'purchase_returns', 'supplier_payments']) m where m <> all(plan_cycles.modules));
        update subscriptions set modules = modules || array(select m from unnest(array['purchase_orders', 'goods_receipts', 'purchase_bills', 'purchase_returns', 'supplier_payments']) m where m <> all(subscriptions.modules));
        grant select, delete on purchase_orders, purchase_order_lines to kalgee_purge;
        """;

    /// <summary>The purge role may read and delete the goods receipt tables (offboarding, TS-026).</summary>
    public const string GoodsReceiptGrants = "grant select, delete on goods_receipts, goods_receipt_lines, goods_receipt_photos to kalgee_purge;";

    /// <summary>
    /// A supplier's bill number is entered once, without regard to case (TS-027, expression index), and the purge role may read and
    /// delete the purchase bill tables (offboarding).
    /// </summary>
    public const string PurchaseBills = """
        create unique index ux_purchase_bills_company_supplier_billno on purchase_bills (company_id, supplier_id, lower(supplier_bill_number));
        grant select, delete on purchase_bills, purchase_bill_lines to kalgee_purge;
        """;

    /// <summary>
    /// Debit notes and supplier payments (TS-028): the allocations of payments are append-only for the application role (SEC-BE-024),
    /// and the purge role may read and delete the four new tables (offboarding).
    /// </summary>
    public const string PayablesAndReturns = """
        revoke update, delete, truncate on payment_allocations from kalgee_app;
        grant select, delete on debit_notes, debit_note_lines, supplier_payments, payment_allocations to kalgee_purge;
        """;

    /// <summary>
    /// Sales (TS-030): customers are searched and sorted by name without regard to case (expression index), the five new modules are
    /// switched on in every existing plan cycle and subscription, and the purge role gets the new tables.
    /// </summary>
    public const string Sales = """
        create index ix_customers_company_name on customers (company_id, lower(name));
        update plan_cycles set modules = modules || array(select m from unnest(array['customers', 'sales_invoices', 'customer_receipts', 'sales_returns', 'delivery_challans']) m where m <> all(plan_cycles.modules));
        update subscriptions set modules = modules || array(select m from unnest(array['customers', 'sales_invoices', 'customer_receipts', 'sales_returns', 'delivery_challans']) m where m <> all(subscriptions.modules));
        grant select, delete on customers, sales_invoices, sales_invoice_lines, sales_invoice_charges to kalgee_purge;
        """;

    /// <summary>
    /// Receipts and allocations (TS-032): the allocations of receipts are append-only for the application role (SEC-BE-027), and the
    /// purge role may read and delete the two new tables (offboarding).
    /// </summary>
    public const string Receivables = """
        revoke update, delete, truncate on receipt_allocations from kalgee_app;
        grant select, delete on customer_receipts, receipt_allocations to kalgee_purge;
        """;

    /// <summary>Credit notes and delivery challans (TS-033): the purge role may read and delete the four new tables (offboarding).</summary>
    public const string ReturnsAndChallans = """
        grant select, delete on credit_notes, credit_note_lines, delivery_challans, delivery_challan_lines to kalgee_purge;
        """;

    /// <summary>Invoice documents (TS-031): the purge role gets the share links.</summary>
    public const string InvoiceDocuments = """
        grant select, delete on invoice_share_links to kalgee_purge;
        """;

    /// <summary>Rolling back: the module lists lose the sales modules.</summary>
    public const string DropSalesData = """
        update plan_cycles set modules = array(select m from unnest(plan_cycles.modules) m where m not in ('customers', 'sales_invoices', 'customer_receipts', 'sales_returns', 'delivery_challans'));
        update subscriptions set modules = array(select m from unnest(subscriptions.modules) m where m not in ('customers', 'sales_invoices', 'customer_receipts', 'sales_returns', 'delivery_challans'));
        """;

    /// <summary>Rolling back: the older approval type CHECK and module list cannot hold the purchasing rows.</summary>
    public const string DropPurchaseOrdersData = """
        delete from approval_requests where request_type = 'purchase-order';
        update plan_cycles set modules = array(select m from unnest(plan_cycles.modules) m where m not in ('purchase_orders', 'goods_receipts', 'purchase_bills', 'purchase_returns', 'supplier_payments'));
        update subscriptions set modules = array(select m from unnest(subscriptions.modules) m where m not in ('purchase_orders', 'goods_receipts', 'purchase_bills', 'purchase_returns', 'supplier_payments'));
        """;

    /// <summary>
    /// The stock engine (TS-017, tech spec 3.3): the FEFO indexes of the holdings (expiry with none last, only holdings with stock), the
    /// ledger append-only for every role but the purge role (as <c>audit_log</c>), the application role without update, delete and
    /// truncate on it, and the purge role's rights on the new tenant tables.
    /// </summary>
    public const string StockEngine = """
        create index ix_inventory_lots_fefo on inventory_lots (company_id, stock_item_id, expiry_date nulls last, received_at, id)
            where qty_on_hand > 0;
        create index ix_stock_batches_fefo on stock_batches (company_id, stock_item_id, expiry_date nulls last, received_at, id)
            where qty_on_hand > 0;
        create or replace function kalgee_stock_movements_append_only() returns trigger language plpgsql as $$
        begin
            if tg_op = 'DELETE' and current_user = 'kalgee_purge' then
                return old;
            end if;
            raise exception 'stock_movements is append-only';
        end
        $$;
        create trigger trg_stock_movements_append_only before update or delete on stock_movements
            for each row execute function kalgee_stock_movements_append_only();
        create trigger trg_stock_movements_no_truncate before truncate on stock_movements
            for each statement execute function kalgee_stock_movements_append_only();
        revoke update, delete, truncate on stock_movements from kalgee_app;
        grant select, delete on inventory_lots, stock_batches, stock_movements, stock_adjustments, approval_requests to kalgee_purge;
        """;

    /// <summary>
    /// The stock masters, price history and alerts (TS-018, TS-019, tech spec 3.7): the indexes EF cannot express, the price history
    /// append-only as the ledger, and the purge role's rights on the new tenant tables.
    /// </summary>
    public const string StockMasters = """
        create unique index ux_raw_materials_company_code on raw_materials (company_id, lower(code));
        create unique index ux_packing_items_company_name on packing_items (company_id, lower(name));
        create unique index ux_labels_company_product_size_language on labels (company_id, product_id, lower(size), lower(language));
        create index ix_labels_company_name on labels (company_id, lower(name));
        create or replace function kalgee_price_history_append_only() returns trigger language plpgsql as $$
        begin
            if tg_op = 'DELETE' and current_user = 'kalgee_purge' then
                return old;
            end if;
            raise exception 'price_history is append-only';
        end
        $$;
        create trigger trg_price_history_append_only before update or delete on price_history
            for each row execute function kalgee_price_history_append_only();
        create trigger trg_price_history_no_truncate before truncate on price_history
            for each statement execute function kalgee_price_history_append_only();
        revoke update, delete, truncate on price_history from kalgee_app;
        grant select, delete on raw_materials, packing_items, labels, price_history, alerts to kalgee_purge;
        """;

    public const string DropStockMastersFunction = "drop function if exists kalgee_price_history_append_only() cascade;";

    public const string DropStockEngineFunction = "drop function if exists kalgee_stock_movements_append_only() cascade;";

    public const string RevokeLeastPrivilege = """
        alter default privileges in schema public revoke select, insert, update, delete on tables from kalgee_app;
        alter default privileges in schema public revoke usage, select on sequences from kalgee_app;
        revoke all on all tables in schema public from kalgee_app, kalgee_purge;
        revoke all on all sequences in schema public from kalgee_app;
        revoke usage on schema public from kalgee_app, kalgee_purge;
        """;

    public const string DropAuditAppendOnlyFunction = "drop function if exists kalgee_audit_log_append_only() cascade;";

    public static IReadOnlyList<string> Create { get; } = [AuditAppendOnly, RoleNameIndexes];
}
