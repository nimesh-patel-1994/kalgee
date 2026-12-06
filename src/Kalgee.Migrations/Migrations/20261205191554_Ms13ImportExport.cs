using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms13ImportExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "import_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity = table.Column<string>(type: "text", nullable: false),
                    format = table.Column<string>(type: "text", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    file_sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    total_rows = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    valid_rows = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    invalid_rows = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    imported_rows = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    updated_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    unchanged_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    duplicate_of_job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error_code = table.Column<string>(type: "text", nullable: true),
                    confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_via_impersonation = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_jobs", x => x.id);
                    table.CheckConstraint("ck_import_jobs_entity", "entity in ('categories', 'brands', 'units', 'suppliers')");
                    table.CheckConstraint("ck_import_jobs_format", "format in ('xlsx', 'csv')");
                    table.CheckConstraint("ck_import_jobs_status", "status in ('validating', 'previewed', 'confirming', 'completed', 'failed')");
                    table.ForeignKey(
                        name: "fk_import_jobs_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tax_rate_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "text", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "text", nullable: false),
                    old_cgst = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: true),
                    old_sgst = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: true),
                    old_igst = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    new_cgst = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    new_sgst = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    new_igst = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    products_affected = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    via_impersonation = table.Column<bool>(type: "boolean", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_rate_changes", x => x.id);
                    table.CheckConstraint("ck_tax_rate_changes_scope", "scope in ('default', 'product')");
                    table.CheckConstraint("ck_tax_rate_changes_source", "source in ('manual', 'apply-default', 'import')");
                    table.ForeignKey(
                        name: "fk_tax_rate_changes_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_rows",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    import_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    action = table.Column<string>(type: "text", nullable: true),
                    natural_key = table.Column<string>(type: "text", nullable: true),
                    values = table.Column<string>(type: "jsonb", nullable: false),
                    errors = table.Column<string>(type: "jsonb", nullable: true),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_rows", x => x.id);
                    table.CheckConstraint("ck_import_rows_action", "action in ('create', 'update', 'unchanged')");
                    table.CheckConstraint("ck_import_rows_status", "status in ('pending', 'valid', 'invalid', 'imported', 'skipped')");
                    table.ForeignKey(
                        name: "fk_import_rows_import_jobs_import_job_id",
                        column: x => x.import_job_id,
                        principalTable: "import_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_import_jobs_company_created",
                table: "import_jobs",
                columns: new[] { "company_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_import_jobs_created",
                table: "import_jobs",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_import_jobs_running",
                table: "import_jobs",
                column: "updated_at",
                filter: "status in ('validating', 'confirming')");

            migrationBuilder.CreateIndex(
                name: "ix_import_rows_job_key",
                table: "import_rows",
                columns: new[] { "import_job_id", "natural_key" });

            migrationBuilder.CreateIndex(
                name: "ix_import_rows_job_status_row",
                table: "import_rows",
                columns: new[] { "import_job_id", "status", "row_number" });

            migrationBuilder.CreateIndex(
                name: "ux_import_rows_job_row",
                table: "import_rows",
                columns: new[] { "import_job_id", "row_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tax_rate_changes_company_changed",
                table: "tax_rate_changes",
                columns: new[] { "company_id", "changed_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.Sql(SchemaSql.TaxRateChangeGrants);
            migrationBuilder.Sql(SchemaSql.ImportGrants);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_rows");

            migrationBuilder.DropTable(
                name: "tax_rate_changes");

            migrationBuilder.DropTable(
                name: "import_jobs");
        }
    }
}
