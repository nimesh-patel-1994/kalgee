using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms14Products : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_import_jobs_entity",
                table: "import_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_files_purpose",
                table: "files");

            migrationBuilder.AddColumn<bool>(
                name: "has_renditions",
                table: "files",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "products",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    barcode = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    global_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    brand_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    visible_on_website = table.Column<bool>(type: "boolean", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    cost_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    mrp = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    selling_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    wholesale_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    hsn_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    tax_type = table.Column<string>(type: "text", nullable: false),
                    tax_on_default = table.Column<bool>(type: "boolean", nullable: false),
                    cgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    sgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_products", x => x.id);
                    table.CheckConstraint("ck_products_category", "(category_id is not null) <> (global_category_id is not null)");
                    table.CheckConstraint("ck_products_hsn", "hsn_code ~ '^[0-9]{4,8}$'");
                    table.CheckConstraint("ck_products_prices", "mrp >= 0 and selling_price >= 0 and selling_price <= mrp and (cost_price is null or cost_price >= 0) and (wholesale_price is null or (wholesale_price >= 0 and wholesale_price <= mrp))");
                    table.CheckConstraint("ck_products_rates", "cgst_rate = sgst_rate and igst_rate = cgst_rate + sgst_rate");
                    table.CheckConstraint("ck_products_tax_type", "tax_type in ('taxable', 'nil-rated', 'exempt', 'zero-rated')");
                    table.ForeignKey(
                        name: "fk_products_brands_brand_id",
                        column: x => x.brand_id,
                        principalTable: "brands",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_global_categories_global_category_id",
                        column: x => x.global_category_id,
                        principalTable: "global_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_units_unit_id",
                        column: x => x.unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_type = table.Column<string>(type: "text", nullable: false),
                    ref_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    holding_kind = table.Column<string>(type: "text", nullable: false),
                    on_hand_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    min_stock_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false, defaultValue: 0m),
                    reorder_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false, defaultValue: 0m),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_items", x => x.id);
                    table.CheckConstraint("ck_stock_items_holding", "holding_kind in ('batch', 'lot')");
                    table.CheckConstraint("ck_stock_items_qty", "on_hand_qty >= 0 and min_stock_qty >= 0 and reorder_qty >= 0");
                    table.CheckConstraint("ck_stock_items_type", "item_type in ('finished-good', 'raw-material', 'packing', 'label')");
                    table.ForeignKey(
                        name: "fk_stock_items_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_items_units_unit_id",
                        column: x => x.unit_id,
                        principalTable: "units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_compliance",
                columns: table => new
                {
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_code = table.Column<string>(type: "text", nullable: false),
                    values = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_compliance", x => x.product_id);
                    table.CheckConstraint("ck_product_compliance_profile", "profile_code in ('food', 'packaged', 'other')");
                    table.ForeignKey(
                        name: "fk_product_compliance_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_compliance_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "product_images",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<short>(type: "smallint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_images", x => x.id);
                    table.CheckConstraint("ck_product_images_sort", "sort_order between 0 and 7");
                    table.ForeignKey(
                        name: "fk_product_images_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_images_files_file_id",
                        column: x => x.file_id,
                        principalTable: "files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_images_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tax_rate_changes_product_id",
                table: "tax_rate_changes",
                column: "product_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_import_jobs_entity",
                table: "import_jobs",
                sql: "entity in ('categories', 'brands', 'units', 'suppliers', 'products')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_files_purpose",
                table: "files",
                sql: "purpose in ('avatar', 'company-logo', 'product-image', 'label-design')");

            migrationBuilder.CreateIndex(
                name: "ix_product_compliance_company_id",
                table: "product_compliance",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_images_file_id",
                table: "product_images",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_images_product_sort",
                table: "product_images",
                columns: new[] { "product_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ux_product_images_company_file",
                table: "product_images",
                columns: new[] { "company_id", "file_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_brand_id",
                table: "products",
                column: "brand_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_category_id",
                table: "products",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_company_brand",
                table: "products",
                columns: new[] { "company_id", "brand_id" },
                filter: "brand_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_products_company_category",
                table: "products",
                columns: new[] { "company_id", "category_id" },
                filter: "category_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_products_company_tax_on_default",
                table: "products",
                column: "company_id",
                filter: "tax_on_default");

            migrationBuilder.CreateIndex(
                name: "ix_products_company_unit",
                table: "products",
                columns: new[] { "company_id", "unit_id" });

            migrationBuilder.CreateIndex(
                name: "ix_products_global_category",
                table: "products",
                column: "global_category_id",
                filter: "global_category_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_products_unit_id",
                table: "products",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_products_company_barcode",
                table: "products",
                columns: new[] { "company_id", "barcode" },
                unique: true,
                filter: "barcode is not null");

            migrationBuilder.CreateIndex(
                name: "ix_stock_items_company_below_min",
                table: "stock_items",
                column: "company_id",
                filter: "min_stock_qty > 0 and on_hand_qty < min_stock_qty");

            migrationBuilder.CreateIndex(
                name: "ix_stock_items_company_unit",
                table: "stock_items",
                columns: new[] { "company_id", "unit_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_items_unit_id",
                table: "stock_items",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_stock_items_company_type_ref",
                table: "stock_items",
                columns: new[] { "company_id", "item_type", "ref_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_tax_rate_changes_products_product_id",
                table: "tax_rate_changes",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id");

            migrationBuilder.Sql(SchemaSql.ProductIndexes);
            migrationBuilder.Sql(SchemaSql.ProductGrants);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_tax_rate_changes_products_product_id",
                table: "tax_rate_changes");

            migrationBuilder.DropTable(
                name: "product_compliance");

            migrationBuilder.DropTable(
                name: "product_images");

            migrationBuilder.DropTable(
                name: "stock_items");

            migrationBuilder.DropTable(
                name: "products");

            migrationBuilder.DropIndex(
                name: "ix_tax_rate_changes_product_id",
                table: "tax_rate_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_import_jobs_entity",
                table: "import_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_files_purpose",
                table: "files");

            migrationBuilder.DropColumn(
                name: "has_renditions",
                table: "files");

            // The old constraint does not know these purposes; their rows would stop it being added back.
            migrationBuilder.Sql("delete from files where purpose in ('product-image', 'label-design')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_import_jobs_entity",
                table: "import_jobs",
                sql: "entity in ('categories', 'brands', 'units', 'suppliers')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_files_purpose",
                table: "files",
                sql: "purpose in ('avatar', 'company-logo')");
        }
    }
}
