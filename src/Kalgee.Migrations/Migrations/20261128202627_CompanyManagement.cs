using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class CompanyManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_status",
                table: "companies");

            migrationBuilder.AddColumn<string>(
                name: "address_line1",
                table: "companies",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "address_line2",
                table: "companies",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "city",
                table: "companies",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "contact_email",
                table: "companies",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "contact_phone",
                table: "companies",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "currency",
                table: "companies",
                type: "character(3)",
                nullable: false,
                defaultValue: "INR");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                table: "companies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "fy_start_month",
                table: "companies",
                type: "smallint",
                nullable: false,
                defaultValue: (short)4);

            migrationBuilder.AddColumn<string>(
                name: "gstin",
                table: "companies",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "logo_file_id",
                table: "companies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pan",
                table: "companies",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "pincode",
                table: "companies",
                type: "character varying(6)",
                maxLength: 6,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "state_code",
                table: "companies",
                type: "character(2)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "timezone",
                table: "companies",
                type: "text",
                nullable: false,
                defaultValue: "Asia/Kolkata");

            migrationBuilder.CreateTable(
                name: "company_status_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "text", nullable: true),
                    to_status = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_status_history", x => x.id);
                    table.CheckConstraint("ck_company_status_history_from", "from_status in ('trial', 'active', 'expired', 'suspended')");
                    table.CheckConstraint("ck_company_status_history_to", "to_status in ('trial', 'active', 'expired', 'suspended')");
                    table.ForeignKey(
                        name: "fk_company_status_history_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gst_states",
                columns: table => new
                {
                    code = table.Column<string>(type: "character(2)", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    is_union_territory = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gst_states", x => x.code);
                });

            migrationBuilder.InsertData(
                table: "gst_states",
                columns: new[] { "code", "is_union_territory", "name" },
                values: new object[,]
                {
                    { "01", true, "Jammu and Kashmir" },
                    { "02", false, "Himachal Pradesh" },
                    { "03", false, "Punjab" },
                    { "04", true, "Chandigarh" },
                    { "05", false, "Uttarakhand" },
                    { "06", false, "Haryana" },
                    { "07", true, "Delhi" },
                    { "08", false, "Rajasthan" },
                    { "09", false, "Uttar Pradesh" },
                    { "10", false, "Bihar" },
                    { "11", false, "Sikkim" },
                    { "12", false, "Arunachal Pradesh" },
                    { "13", false, "Nagaland" },
                    { "14", false, "Manipur" },
                    { "15", false, "Mizoram" },
                    { "16", false, "Tripura" },
                    { "17", false, "Meghalaya" },
                    { "18", false, "Assam" },
                    { "19", false, "West Bengal" },
                    { "20", false, "Jharkhand" },
                    { "21", false, "Odisha" },
                    { "22", false, "Chhattisgarh" },
                    { "23", false, "Madhya Pradesh" },
                    { "24", false, "Gujarat" },
                    { "25", true, "Daman and Diu" },
                    { "26", true, "Dadra and Nagar Haveli and Daman and Diu" },
                    { "27", false, "Maharashtra" },
                    { "28", false, "Andhra Pradesh (before division)" },
                    { "29", false, "Karnataka" },
                    { "30", false, "Goa" },
                    { "31", true, "Lakshadweep" },
                    { "32", false, "Kerala" },
                    { "33", false, "Tamil Nadu" },
                    { "34", true, "Puducherry" },
                    { "35", true, "Andaman and Nicobar Islands" },
                    { "36", false, "Telangana" },
                    { "37", false, "Andhra Pradesh" },
                    { "38", true, "Ladakh" },
                    { "97", true, "Other Territory" },
                    { "99", false, "Centre Jurisdiction" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_companies_logo_file_id",
                table: "companies",
                column: "logo_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_companies_state_code",
                table: "companies",
                column: "state_code");

            migrationBuilder.CreateIndex(
                name: "ix_companies_status_name",
                table: "companies",
                columns: new[] { "status", "name" },
                filter: "deleted_at is null");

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

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_fy_start_month",
                table: "companies",
                sql: "fy_start_month between 1 and 12");

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_pincode",
                table: "companies",
                sql: "pincode ~ '^[1-9][0-9]{5}$'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_status",
                table: "companies",
                sql: "status in ('trial', 'active', 'expired', 'suspended')");

            migrationBuilder.CreateIndex(
                name: "ix_company_status_history_company_changed",
                table: "company_status_history",
                columns: new[] { "company_id", "changed_at" },
                descending: new[] { false, true });

            migrationBuilder.AddForeignKey(
                name: "fk_companies_files_logo_file_id",
                table: "companies",
                column: "logo_file_id",
                principalTable: "files",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_companies_gst_states_state_code",
                table: "companies",
                column: "state_code",
                principalTable: "gst_states",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_companies_files_logo_file_id",
                table: "companies");

            migrationBuilder.DropForeignKey(
                name: "fk_companies_gst_states_state_code",
                table: "companies");

            migrationBuilder.DropTable(
                name: "company_status_history");

            migrationBuilder.DropTable(
                name: "gst_states");

            migrationBuilder.DropIndex(
                name: "ix_companies_logo_file_id",
                table: "companies");

            migrationBuilder.DropIndex(
                name: "ix_companies_state_code",
                table: "companies");

            migrationBuilder.DropIndex(
                name: "ix_companies_status_name",
                table: "companies");

            migrationBuilder.DropIndex(
                name: "ux_companies_gstin",
                table: "companies");

            migrationBuilder.DropIndex(
                name: "ux_companies_pan",
                table: "companies");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_fy_start_month",
                table: "companies");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_pincode",
                table: "companies");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_status",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "address_line1",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "address_line2",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "city",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "contact_email",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "contact_phone",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "currency",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "fy_start_month",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "gstin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "logo_file_id",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "pan",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "pincode",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "state_code",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "timezone",
                table: "companies");

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_status",
                table: "companies",
                sql: "status in ('trial', 'active', 'suspended')");
        }
    }
}
