using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms13MasterConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "master_configuration",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    feature_code = table.Column<string>(type: "text", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    settings = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_master_configuration", x => x.id);
                    table.CheckConstraint("ck_master_configuration_feature", "feature_code in ('whatsapp', 'sms', 'email', 'store_razorpay', 'cod', 'custom_domain', 'ecommerce_settings', 'production_rmc', 'payroll', 'ca_monthly_pack', 'ca_include_salary')");
                    table.ForeignKey(
                        name: "fk_master_configuration_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_master_configuration_company_feature",
                table: "master_configuration",
                columns: new[] { "company_id", "feature_code" },
                unique: true);

            migrationBuilder.Sql(SchemaSql.MasterConfigurationSchema);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "master_configuration");
        }
    }
}
