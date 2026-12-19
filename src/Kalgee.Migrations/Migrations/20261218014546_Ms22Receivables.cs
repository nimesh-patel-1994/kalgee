using System;
using Kalgee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms22Receivables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_receipts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_on = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    mode = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    allocated_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_receipts", x => x.id);
                    table.CheckConstraint("ck_customer_receipts_allocated", "allocated_amount >= 0 and allocated_amount <= amount");
                    table.CheckConstraint("ck_customer_receipts_amount", "amount > 0");
                    table.CheckConstraint("ck_customer_receipts_mode", "mode in ('cash', 'upi', 'card', 'bank', 'cheque')");
                    table.CheckConstraint("ck_customer_receipts_party", "customer_id is not null or sales_invoice_id is not null");
                    table.ForeignKey(
                        name: "fk_customer_receipts_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_receipts_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_receipts_sales_invoices_sales_invoice_id",
                        column: x => x.sales_invoice_id,
                        principalTable: "sales_invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipt_allocations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    allocated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_receipt_allocations", x => x.id);
                    table.CheckConstraint("ck_receipt_allocations_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_receipt_allocations_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_receipt_allocations_customer_receipts_customer_receipt_id",
                        column: x => x.customer_receipt_id,
                        principalTable: "customer_receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_receipt_allocations_sales_invoices_sales_invoice_id",
                        column: x => x.sales_invoice_id,
                        principalTable: "sales_invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_receipts_company_customer_date",
                table: "customer_receipts",
                columns: new[] { "company_id", "customer_id", "received_on", "id" },
                filter: "customer_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_customer_receipts_customer_id",
                table: "customer_receipts",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_receipts_sales_invoice_id",
                table: "customer_receipts",
                column: "sales_invoice_id");

            migrationBuilder.CreateIndex(
                name: "ux_customer_receipts_company_number",
                table: "customer_receipts",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_receipt_allocations_company_invoice",
                table: "receipt_allocations",
                columns: new[] { "company_id", "sales_invoice_id" });

            migrationBuilder.CreateIndex(
                name: "ix_receipt_allocations_company_receipt",
                table: "receipt_allocations",
                columns: new[] { "company_id", "customer_receipt_id" });

            migrationBuilder.CreateIndex(
                name: "ix_receipt_allocations_customer_receipt_id",
                table: "receipt_allocations",
                column: "customer_receipt_id");

            migrationBuilder.CreateIndex(
                name: "ix_receipt_allocations_sales_invoice_id",
                table: "receipt_allocations",
                column: "sales_invoice_id");

            migrationBuilder.Sql(SchemaSql.Receivables);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "receipt_allocations");

            migrationBuilder.DropTable(
                name: "customer_receipts");
        }
    }
}
