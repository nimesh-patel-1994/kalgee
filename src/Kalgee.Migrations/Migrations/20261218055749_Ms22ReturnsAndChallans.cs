using System;
using Kalgee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms22ReturnsAndChallans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "credit_notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sales_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    invoice_type = table.Column<string>(type: "text", nullable: false),
                    supply_type = table.Column<string>(type: "text", nullable: false),
                    place_of_supply_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    taxable_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    round_off = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    grand_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credit_notes", x => x.id);
                    table.CheckConstraint("ck_credit_notes_amounts", "taxable_total >= 0 and cgst_total >= 0 and sgst_total >= 0 and igst_total >= 0 and grand_total >= 0");
                    table.CheckConstraint("ck_credit_notes_invoice_type", "invoice_type in ('b2b', 'b2c')");
                    table.CheckConstraint("ck_credit_notes_round_off", "round_off >= -0.50 and round_off <= 0.50");
                    table.CheckConstraint("ck_credit_notes_supply_type", "supply_type in ('intra-state', 'inter-state')");
                    table.ForeignKey(
                        name: "fk_credit_notes_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_credit_notes_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_credit_notes_gst_states_place_of_supply_state_code",
                        column: x => x.place_of_supply_state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_credit_notes_sales_invoices_sales_invoice_id",
                        column: x => x.sales_invoice_id,
                        principalTable: "sales_invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_challans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    challan_date = table.Column<DateOnly>(type: "date", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consignee_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    consignee_address = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    value_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_challans", x => x.id);
                    table.CheckConstraint("ck_delivery_challans_purpose", "purpose in ('exhibition', 'on-approval', 'other')");
                    table.CheckConstraint("ck_delivery_challans_status", "status in ('open', 'closed')");
                    table.CheckConstraint("ck_delivery_challans_value", "value_total >= 0");
                    table.ForeignKey(
                        name: "fk_delivery_challans_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_challans_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_note_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_invoice_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    restocked = table.Column<bool>(type: "boolean", nullable: false),
                    taxable = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credit_note_lines", x => x.id);
                    table.CheckConstraint("ck_credit_note_lines_amounts", "quantity > 0 and taxable >= 0 and cgst_amount >= 0 and sgst_amount >= 0 and igst_amount >= 0");
                    table.ForeignKey(
                        name: "fk_credit_note_lines_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_credit_note_lines_credit_notes_credit_note_id",
                        column: x => x.credit_note_id,
                        principalTable: "credit_notes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_credit_note_lines_sales_invoice_lines_sales_invoice_line_id",
                        column: x => x.sales_invoice_line_id,
                        principalTable: "sales_invoice_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_challan_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivery_challan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<short>(type: "smallint", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    invoiced_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    returned_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_challan_lines", x => x.id);
                    table.CheckConstraint("ck_delivery_challan_lines_open", "invoiced_qty >= 0 and returned_qty >= 0 and invoiced_qty + returned_qty <= quantity");
                    table.CheckConstraint("ck_delivery_challan_lines_quantity", "quantity > 0 and rate >= 0");
                    table.ForeignKey(
                        name: "fk_delivery_challan_lines_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_challan_lines_delivery_challans_delivery_challan_id",
                        column: x => x.delivery_challan_id,
                        principalTable: "delivery_challans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_delivery_challan_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_challan_lines_stock_batches_stock_batch_id",
                        column: x => x.stock_batch_id,
                        principalTable: "stock_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_challan_lines_stock_items_stock_item_id",
                        column: x => x.stock_item_id,
                        principalTable: "stock_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_delivery_challan_id",
                table: "sales_invoices",
                column: "delivery_challan_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_lines_delivery_challan_line_id",
                table: "sales_invoice_lines",
                column: "delivery_challan_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_note_lines_company_id",
                table: "credit_note_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_note_lines_credit_note_id",
                table: "credit_note_lines",
                column: "credit_note_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_note_lines_sales_invoice_line_id",
                table: "credit_note_lines",
                column: "sales_invoice_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_company_customer_date",
                table: "credit_notes",
                columns: new[] { "company_id", "customer_id", "note_date", "id" },
                filter: "customer_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_company_date",
                table: "credit_notes",
                columns: new[] { "company_id", "note_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_company_invoice",
                table: "credit_notes",
                columns: new[] { "company_id", "sales_invoice_id" });

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_customer_id",
                table: "credit_notes",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_place_of_supply_state_code",
                table: "credit_notes",
                column: "place_of_supply_state_code");

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_sales_invoice_id",
                table: "credit_notes",
                column: "sales_invoice_id");

            migrationBuilder.CreateIndex(
                name: "ux_credit_notes_company_number",
                table: "credit_notes",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challan_lines_challan",
                table: "delivery_challan_lines",
                columns: new[] { "delivery_challan_id", "line_no" });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challan_lines_company_id",
                table: "delivery_challan_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challan_lines_product_id",
                table: "delivery_challan_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challan_lines_stock_batch_id",
                table: "delivery_challan_lines",
                column: "stock_batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challan_lines_stock_item_id",
                table: "delivery_challan_lines",
                column: "stock_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challans_company_status_date",
                table: "delivery_challans",
                columns: new[] { "company_id", "status", "challan_date" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_challans_customer_id",
                table: "delivery_challans",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ux_delivery_challans_company_number",
                table: "delivery_challans",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_invoice_lines_delivery_challan_lines_delivery_challan",
                table: "sales_invoice_lines",
                column: "delivery_challan_line_id",
                principalTable: "delivery_challan_lines",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_invoices_delivery_challans_delivery_challan_id",
                table: "sales_invoices",
                column: "delivery_challan_id",
                principalTable: "delivery_challans",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(SchemaSql.ReturnsAndChallans);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_sales_invoice_lines_delivery_challan_lines_delivery_challan",
                table: "sales_invoice_lines");

            migrationBuilder.DropForeignKey(
                name: "fk_sales_invoices_delivery_challans_delivery_challan_id",
                table: "sales_invoices");

            migrationBuilder.DropTable(
                name: "credit_note_lines");

            migrationBuilder.DropTable(
                name: "delivery_challan_lines");

            migrationBuilder.DropTable(
                name: "credit_notes");

            migrationBuilder.DropTable(
                name: "delivery_challans");

            migrationBuilder.DropIndex(
                name: "ix_sales_invoices_delivery_challan_id",
                table: "sales_invoices");

            migrationBuilder.DropIndex(
                name: "ix_sales_invoice_lines_delivery_challan_line_id",
                table: "sales_invoice_lines");
        }
    }
}
