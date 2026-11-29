namespace Kalgee.Infrastructure.Persistence;

/// <summary>
/// Database objects the EF model cannot describe. The migration runs them; test databases built from the model run
/// <see cref="Create"/> as well. Change them only together with a new migration.
/// </summary>
public static class SchemaSql
{
    /// <summary>
    /// <c>audit_log</c> is append-only: UPDATE, DELETE and TRUNCATE always raise, with no session bypass. The retention purge of
    /// WB-1.2.4 must run under a separate database role.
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
