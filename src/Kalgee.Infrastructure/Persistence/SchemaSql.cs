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
