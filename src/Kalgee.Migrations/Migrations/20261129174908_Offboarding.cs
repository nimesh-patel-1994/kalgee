using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Offboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_companies_gstin",
                table: "companies");

            migrationBuilder.DropIndex(
                name: "ux_companies_pan",
                table: "companies");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "purged_at",
                table: "companies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "offboarding_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    retention_until = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    export_file_key = table.Column<string>(type: "text", nullable: true),
                    exported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    pending_file_keys = table.Column<string[]>(type: "text[]", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offboarding_requests", x => x.id);
                    table.CheckConstraint("ck_offboarding_requests_status", "status in ('requested', 'exporting', 'exported', 'export-failed', 'deleted', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_offboarding_requests_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_companies_gstin",
                table: "companies",
                column: "gstin",
                unique: true,
                filter: "purged_at is null");

            migrationBuilder.CreateIndex(
                name: "ux_companies_pan",
                table: "companies",
                column: "pan",
                unique: true,
                filter: "purged_at is null");

            migrationBuilder.CreateIndex(
                name: "ix_offboarding_status_retention",
                table: "offboarding_requests",
                columns: new[] { "status", "retention_until" });

            migrationBuilder.CreateIndex(
                name: "ux_offboarding_open",
                table: "offboarding_requests",
                column: "company_id",
                unique: true,
                filter: "status not in ('deleted', 'cancelled')");

            migrationBuilder.Sql(SchemaSql.AuditPurgeDelete);
            migrationBuilder.Sql(SchemaSql.OffboardingGrants);
            migrationBuilder.Sql(SchemaSql.PaymentHistoryIndex);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop index ix_subscription_payments_company_history;");
            migrationBuilder.Sql(SchemaSql.RevokeOffboarding);

            migrationBuilder.DropTable(
                name: "offboarding_requests");

            migrationBuilder.DropIndex(
                name: "ux_companies_gstin",
                table: "companies");

            migrationBuilder.DropIndex(
                name: "ux_companies_pan",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "purged_at",
                table: "companies");

            migrationBuilder.CreateIndex(
                name: "ux_companies_gstin",
                table: "companies",
                column: "gstin",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_companies_pan",
                table: "companies",
                column: "pan",
                unique: true);
        }
    }
}
