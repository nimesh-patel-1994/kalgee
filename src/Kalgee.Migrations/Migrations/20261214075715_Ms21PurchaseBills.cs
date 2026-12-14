using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms21PurchaseBills : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_bills",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_bill_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    bill_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    goods_receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supplier_gstin = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    supplier_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    supply_type = table.Column<string>(type: "text", nullable: false),
                    freight = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    freight_igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    freight_cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    freight_sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    freight_igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    other_charges = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    other_charges_igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    other_charges_cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    other_charges_sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    other_charges_igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    round_off = table.Column<decimal>(type: "numeric(3,2)", precision: 3, scale: 2, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    grand_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    attachment_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_bills", x => x.id);
                    table.CheckConstraint("ck_purchase_bills_amounts", "freight >= 0 and other_charges >= 0 and grand_total >= 0");
                    table.CheckConstraint("ck_purchase_bills_round_off", "round_off >= -0.99 and round_off <= 0.99");
                    table.CheckConstraint("ck_purchase_bills_supply_type", "supply_type in ('intra-state', 'inter-state')");
                    table.ForeignKey(
                        name: "fk_purchase_bills_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bills_files_attachment_file_id",
                        column: x => x.attachment_file_id,
                        principalTable: "files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bills_goods_receipts_goods_receipt_id",
                        column: x => x.goods_receipt_id,
                        principalTable: "goods_receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bills_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_bill_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_bill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<short>(type: "smallint", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hsn_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    goods_receipt_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    inventory_lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stock_batch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    discount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    taxable = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    cgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    sgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    returned_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_bill_lines", x => x.id);
                    table.CheckConstraint("ck_purchase_bill_lines_holding", "(inventory_lot_id is null) <> (stock_batch_id is null)");
                    table.CheckConstraint("ck_purchase_bill_lines_quantity", "quantity > 0 and rate >= 0 and discount >= 0 and taxable >= 0");
                    table.CheckConstraint("ck_purchase_bill_lines_returned", "returned_qty >= 0 and returned_qty <= quantity");
                    table.ForeignKey(
                        name: "fk_purchase_bill_lines_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bill_lines_goods_receipt_lines_goods_receipt_line_",
                        column: x => x.goods_receipt_line_id,
                        principalTable: "goods_receipt_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bill_lines_inventory_lots_inventory_lot_id",
                        column: x => x.inventory_lot_id,
                        principalTable: "inventory_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bill_lines_purchase_bills_purchase_bill_id",
                        column: x => x.purchase_bill_id,
                        principalTable: "purchase_bills",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_purchase_bill_lines_stock_batches_stock_batch_id",
                        column: x => x.stock_batch_id,
                        principalTable: "stock_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_bill_lines_stock_items_stock_item_id",
                        column: x => x.stock_item_id,
                        principalTable: "stock_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bill_lines_company_id",
                table: "purchase_bill_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bill_lines_goods_receipt_line_id",
                table: "purchase_bill_lines",
                column: "goods_receipt_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bill_lines_inventory_lot_id",
                table: "purchase_bill_lines",
                column: "inventory_lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bill_lines_purchase_bill_id",
                table: "purchase_bill_lines",
                column: "purchase_bill_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bill_lines_stock_batch_id",
                table: "purchase_bill_lines",
                column: "stock_batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bill_lines_stock_item_id",
                table: "purchase_bill_lines",
                column: "stock_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bills_attachment_file_id",
                table: "purchase_bills",
                column: "attachment_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bills_company_date",
                table: "purchase_bills",
                columns: new[] { "company_id", "bill_date", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bills_company_grn",
                table: "purchase_bills",
                columns: new[] { "company_id", "goods_receipt_id" },
                filter: "goods_receipt_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bills_company_supplier_date",
                table: "purchase_bills",
                columns: new[] { "company_id", "supplier_id", "bill_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bills_goods_receipt_id",
                table: "purchase_bills",
                column: "goods_receipt_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_bills_supplier_id",
                table: "purchase_bills",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ux_purchase_bills_company_attachment",
                table: "purchase_bills",
                columns: new[] { "company_id", "attachment_file_id" },
                unique: true,
                filter: "attachment_file_id is not null");

            migrationBuilder.CreateIndex(
                name: "ux_purchase_bills_company_number",
                table: "purchase_bills",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.Sql(SchemaSql.PurchaseBills);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_bill_lines");

            migrationBuilder.DropTable(
                name: "purchase_bills");
        }
    }
}
