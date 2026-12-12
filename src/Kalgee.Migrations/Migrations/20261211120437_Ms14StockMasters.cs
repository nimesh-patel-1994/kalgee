using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms14StockMasters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alerts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    holding_id = table.Column<Guid>(type: "uuid", nullable: true),
                    threshold_days = table.Column<short>(type: "smallint", nullable: true),
                    on_hand_at_raise = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    raised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    acknowledged_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alerts", x => x.id);
                    table.CheckConstraint("ck_alerts_kind", "kind in ('low-stock', 'expiry')");
                    table.ForeignKey(
                        name: "fk_alerts_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_alerts_stock_items_stock_item_id",
                        column: x => x.stock_item_id,
                        principalTable: "stock_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "labels",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    size = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    language = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    design_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_labels", x => x.id);
                    table.CheckConstraint("ck_labels_price", "price is null or price >= 0");
                    table.ForeignKey(
                        name: "fk_labels_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_labels_files_design_file_id",
                        column: x => x.design_file_id,
                        principalTable: "files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_labels_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_labels_units_unit_id",
                        column: x => x.unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "packing_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_packing_items", x => x.id);
                    table.CheckConstraint("ck_packing_items_kind", "kind in ('box', 'pouch', 'bottle', 'cap', 'carton', 'other')");
                    table.CheckConstraint("ck_packing_items_price", "price is null or price >= 0");
                    table.ForeignKey(
                        name: "fk_packing_items_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_packing_items_units_unit_id",
                        column: x => x.unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    inventory_lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "text", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    effective_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_history", x => x.id);
                    table.CheckConstraint("ck_price_history_amounts", "unit_price >= 0 and quantity > 0");
                    table.CheckConstraint("ck_price_history_source", "source in ('opening', 'stock-in', 'purchase')");
                    table.ForeignKey(
                        name: "fk_price_history_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_history_inventory_lots_inventory_lot_id",
                        column: x => x.inventory_lot_id,
                        principalTable: "inventory_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_history_stock_items_stock_item_id",
                        column: x => x.stock_item_id,
                        principalTable: "stock_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "raw_materials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    standard_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_raw_materials", x => x.id);
                    table.CheckConstraint("ck_raw_materials_price", "standard_price is null or standard_price >= 0");
                    table.ForeignKey(
                        name: "fk_raw_materials_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_raw_materials_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_raw_materials_suppliers_default_supplier_id",
                        column: x => x.default_supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_raw_materials_units_unit_id",
                        column: x => x.unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_company_source_occurred",
                table: "stock_movements",
                columns: new[] { "company_id", "movement_source", "occurred_at", "id" },
                descending: new[] { false, false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_stock_batches_company_expiry",
                table: "stock_batches",
                columns: new[] { "company_id", "expiry_date" },
                filter: "qty_on_hand > 0 and expiry_date is not null");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_lots_company_expiry",
                table: "inventory_lots",
                columns: new[] { "company_id", "expiry_date" },
                filter: "qty_on_hand > 0 and expiry_date is not null");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_company_raised",
                table: "alerts",
                columns: new[] { "company_id", "raised_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_stock_item_id",
                table: "alerts",
                column: "stock_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_alerts_expiry_once",
                table: "alerts",
                columns: new[] { "company_id", "holding_id", "threshold_days" },
                unique: true,
                filter: "kind = 'expiry'");

            migrationBuilder.CreateIndex(
                name: "ux_alerts_open",
                table: "alerts",
                columns: new[] { "company_id", "kind", "stock_item_id", "holding_id", "threshold_days" },
                unique: true,
                filter: "resolved_at is null")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_labels_company_id",
                table: "labels",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_labels_design_file_id",
                table: "labels",
                column: "design_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_labels_product_id",
                table: "labels",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_labels_unit_id",
                table: "labels",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_packing_items_company_id",
                table: "packing_items",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_packing_items_unit_id",
                table: "packing_items",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_history_company_item_effective",
                table: "price_history",
                columns: new[] { "company_id", "stock_item_id", "effective_at", "id" },
                descending: new[] { false, false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_price_history_inventory_lot_id",
                table: "price_history",
                column: "inventory_lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_history_stock_item_id",
                table: "price_history",
                column: "stock_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_raw_materials_category_id",
                table: "raw_materials",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_raw_materials_company_id",
                table: "raw_materials",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_raw_materials_default_supplier_id",
                table: "raw_materials",
                column: "default_supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_raw_materials_unit_id",
                table: "raw_materials",
                column: "unit_id");

            migrationBuilder.Sql(SchemaSql.StockMasters);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alerts");

            migrationBuilder.DropTable(
                name: "labels");

            migrationBuilder.DropTable(
                name: "packing_items");

            migrationBuilder.DropTable(
                name: "price_history");

            migrationBuilder.DropTable(
                name: "raw_materials");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_company_source_occurred",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_batches_company_expiry",
                table: "stock_batches");

            migrationBuilder.DropIndex(
                name: "ix_inventory_lots_company_expiry",
                table: "inventory_lots");

            migrationBuilder.Sql(SchemaSql.DropStockMastersFunction);
        }
    }
}
