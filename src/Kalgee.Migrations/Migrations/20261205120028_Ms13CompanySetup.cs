using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms13CompanySetup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fssai_licence_number = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    bank_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bank_branch = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bank_ifsc = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    bank_account_holder = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    invoice_template = table.Column<string>(type: "text", nullable: false),
                    invoice_prefix = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    expiry_alert_days = table.Column<short[]>(type: "smallint[]", nullable: false),
                    approval_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    idle_timeout_minutes = table.Column<short>(type: "smallint", nullable: true),
                    rmc_price_basis = table.Column<string>(type: "text", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_settings", x => x.id);
                    table.CheckConstraint("ck_company_settings_alert_days", "cardinality(expiry_alert_days) between 1 and 3");
                    table.CheckConstraint("ck_company_settings_approval", "approval_value >= 0");
                    table.CheckConstraint("ck_company_settings_fssai", "fssai_licence_number ~ '^[0-9]{14}$'");
                    table.CheckConstraint("ck_company_settings_idle", "idle_timeout_minutes between 5 and 240");
                    table.CheckConstraint("ck_company_settings_ifsc", "bank_ifsc ~ '^[A-Z]{4}0[A-Z0-9]{6}$'");
                    table.CheckConstraint("ck_company_settings_prefix", "invoice_prefix ~ '^[A-Z0-9]{1,5}$'");
                    table.CheckConstraint("ck_company_settings_rmc", "rmc_price_basis in ('latest', 'average', 'batch_actual')");
                    table.CheckConstraint("ck_company_settings_template", "invoice_template in ('standard', 'thermal')");
                    table.ForeignKey(
                        name: "fk_company_settings_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "units",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    decimals = table.Column<short>(type: "smallint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_units", x => x.id);
                    table.CheckConstraint("ck_units_decimals", "decimals between 0 and 3");
                    table.ForeignKey(
                        name: "fk_units_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unit_conversions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unit_conversions", x => x.id);
                    table.CheckConstraint("ck_unit_conversions_factor", "factor > 0 and factor <= 1000000");
                    table.CheckConstraint("ck_unit_conversions_units", "from_unit_id <> to_unit_id");
                    table.ForeignKey(
                        name: "fk_unit_conversions_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_unit_conversions_units_from_unit_id",
                        column: x => x.from_unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_unit_conversions_units_to_unit_id",
                        column: x => x.to_unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_company_settings_company",
                table: "company_settings",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_unit_conversions_company_to",
                table: "unit_conversions",
                columns: new[] { "company_id", "to_unit_id" });

            migrationBuilder.CreateIndex(
                name: "ix_unit_conversions_from_unit_id",
                table: "unit_conversions",
                column: "from_unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_unit_conversions_to_unit_id",
                table: "unit_conversions",
                column: "to_unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_unit_conversions_company_from",
                table: "unit_conversions",
                columns: new[] { "company_id", "from_unit_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_units_company_id",
                table: "units",
                column: "company_id");

            migrationBuilder.Sql(SchemaSql.UnitCodeIndex);
            migrationBuilder.Sql(SchemaSql.CompanySettingsDefaults);
            migrationBuilder.Sql(SchemaSql.CompanySetupGrants);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaSql.RevokeCompanySecretPurge);

            migrationBuilder.DropTable(
                name: "company_settings");

            migrationBuilder.DropTable(
                name: "unit_conversions");

            migrationBuilder.DropTable(
                name: "units");
        }
    }
}
