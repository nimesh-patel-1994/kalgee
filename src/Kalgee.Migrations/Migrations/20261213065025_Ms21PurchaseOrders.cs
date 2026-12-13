using System;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms21PurchaseOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_approval_requests_company_type_entity",
                table: "approval_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_approval_requests_type",
                table: "approval_requests");

            migrationBuilder.AddColumn<decimal>(
                name: "po_approval_value",
                table: "company_settings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: false),
                    expected_date = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    approval = table.Column<string>(type: "text", nullable: false),
                    approval_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rejection_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    source_alert_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    grand_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_orders", x => x.id);
                    table.CheckConstraint("ck_purchase_orders_amounts", "subtotal >= 0 and tax_total >= 0 and grand_total >= 0");
                    table.CheckConstraint("ck_purchase_orders_approval", "approval in ('none', 'pending', 'rejected')");
                    table.CheckConstraint("ck_purchase_orders_expected_date", "expected_date is null or expected_date >= order_date");
                    table.CheckConstraint("ck_purchase_orders_status", "status in ('draft', 'approved', 'partly-received', 'closed', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_purchase_orders_alerts_source_alert_id",
                        column: x => x.source_alert_id,
                        principalTable: "alerts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_approval_requests_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "approval_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<short>(type: "smallint", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    cgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    sgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    taxable = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    received_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    billed_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_lines", x => x.id);
                    table.CheckConstraint("ck_purchase_order_lines_billed", "billed_qty >= 0 and billed_qty <= received_qty");
                    table.CheckConstraint("ck_purchase_order_lines_quantity", "quantity > 0 and rate >= 0");
                    table.CheckConstraint("ck_purchase_order_lines_received", "received_qty >= 0 and received_qty <= quantity");
                    table.ForeignKey(
                        name: "fk_purchase_order_lines_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_order_lines_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_purchase_order_lines_stock_items_stock_item_id",
                        column: x => x.stock_item_id,
                        principalTable: "stock_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "modules",
                columns: new[] { "code", "allowed_actions", "name", "sort_order" },
                values: new object[,]
                {
                    { "goods_receipts", new[] { "view", "create" }, "Goods receipts", 16 },
                    { "purchase_bills", new[] { "view", "create" }, "Purchase bills", 17 },
                    { "purchase_orders", new[] { "view", "create", "edit" }, "Purchase orders", 15 },
                    { "purchase_returns", new[] { "view", "create" }, "Purchase returns", 18 },
                    { "supplier_payments", new[] { "view", "create" }, "Supplier payments", 19 }
                });

            migrationBuilder.InsertData(
                table: "admin_role_permissions",
                columns: new[] { "action", "admin_role_id", "module_code", "created_at", "created_by", "updated_at", "updated_by" },
                values: new object[,]
                {
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "goods_receipts", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "goods_receipts", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_bills", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_bills", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_orders", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_orders", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_orders", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_returns", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_returns", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "supplier_payments", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "supplier_payments", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null }
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_company_settings_po_approval_value",
                table: "company_settings",
                sql: "po_approval_value >= 0");

            migrationBuilder.CreateIndex(
                name: "ux_approval_requests_company_type_entity",
                table: "approval_requests",
                columns: new[] { "company_id", "request_type", "entity_id" },
                unique: true,
                filter: "status = 'pending'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_approval_requests_type",
                table: "approval_requests",
                sql: "request_type in ('stock-adjustment', 'stock-wastage', 'purchase-order')");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_order_lines_company_id",
                table: "purchase_order_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_order_lines_stock_item_id",
                table: "purchase_order_lines",
                column: "stock_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_purchase_order_lines_order_item",
                table: "purchase_order_lines",
                columns: new[] { "purchase_order_id", "stock_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_approval_request_id",
                table: "purchase_orders",
                column: "approval_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_company_approval",
                table: "purchase_orders",
                column: "company_id",
                filter: "approval = 'pending'");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_company_status_date",
                table: "purchase_orders",
                columns: new[] { "company_id", "status", "order_date", "id" },
                descending: new[] { false, false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_company_supplier",
                table: "purchase_orders",
                columns: new[] { "company_id", "supplier_id", "order_date" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_source_alert_id",
                table: "purchase_orders",
                column: "source_alert_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_supplier_id",
                table: "purchase_orders",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ux_purchase_orders_company_number",
                table: "purchase_orders",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_purchase_orders_company_source_alert",
                table: "purchase_orders",
                columns: new[] { "company_id", "source_alert_id" },
                unique: true,
                filter: "source_alert_id is not null and status <> 'cancelled'");

            migrationBuilder.Sql(SchemaSql.PurchaseOrders);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaSql.DropPurchaseOrdersData);

            migrationBuilder.DropTable(
                name: "purchase_order_lines");

            migrationBuilder.DropTable(
                name: "purchase_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_company_settings_po_approval_value",
                table: "company_settings");

            migrationBuilder.DropIndex(
                name: "ux_approval_requests_company_type_entity",
                table: "approval_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_approval_requests_type",
                table: "approval_requests");

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "goods_receipts" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "goods_receipts" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_bills" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_bills" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_orders" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_orders" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_orders" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_returns" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "purchase_returns" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "supplier_payments" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "supplier_payments" });

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "goods_receipts");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "purchase_bills");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "purchase_orders");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "purchase_returns");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "po_approval_value",
                table: "company_settings");

            migrationBuilder.CreateIndex(
                name: "ux_approval_requests_company_type_entity",
                table: "approval_requests",
                columns: new[] { "company_id", "request_type", "entity_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_approval_requests_type",
                table: "approval_requests",
                sql: "request_type in ('stock-adjustment', 'stock-wastage')");
        }
    }
}
