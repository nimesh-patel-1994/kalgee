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

    public const string DropAuditAppendOnlyFunction = "drop function if exists kalgee_audit_log_append_only() cascade;";

    public static IReadOnlyList<string> Create { get; } = [AuditAppendOnly, RoleNameIndexes];
}
