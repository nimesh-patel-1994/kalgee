using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms22SalesInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    mobile = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    gstin = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    billing_line1 = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    billing_line2 = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    billing_city = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    billing_pincode = table.Column<string>(type: "character(6)", fixedLength: true, maxLength: 6, nullable: true),
                    shipping_line1 = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    shipping_line2 = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    shipping_city = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    shipping_pincode = table.Column<string>(type: "character(6)", fixedLength: true, maxLength: 6, nullable: true),
                    shipping_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: true),
                    customer_type = table.Column<string>(type: "text", nullable: false),
                    payment_terms_days = table.Column<short>(type: "smallint", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customers", x => x.id);
                    table.CheckConstraint("ck_customers_customer_type", "customer_type in ('retail', 'wholesale')");
                    table.CheckConstraint("ck_customers_payment_terms", "payment_terms_days >= 0 and payment_terms_days <= 365");
                    table.ForeignKey(
                        name: "fk_customers_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customers_gst_states_shipping_state_code",
                        column: x => x.shipping_state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customers_gst_states_state_code",
                        column: x => x.state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    bill_type = table.Column<string>(type: "text", nullable: false),
                    invoice_type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    buyer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    buyer_mobile = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    buyer_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    buyer_gstin = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    buyer_address = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    buyer_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: true),
                    ship_to_address = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    ship_to_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: true),
                    seller_gstin = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    seller_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    place_of_supply_state_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    supply_type = table.Column<string>(type: "text", nullable: false),
                    prices_include_tax = table.Column<bool>(type: "boolean", nullable: false),
                    taxable_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    charges_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    round_off = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    grand_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    transporter_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    transporter_id = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    vehicle_number = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    eway_bill_number = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    irn = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ack_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ack_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    signed_qr = table.Column<string>(type: "text", nullable: true),
                    delivery_challan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "text", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    provisional_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    device_created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by = table.Column<Guid>(type: "uuid", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sales_invoices", x => x.id);
                    table.CheckConstraint("ck_sales_invoices_b2b", "invoice_type = 'b2c' or buyer_gstin is not null");
                    table.CheckConstraint("ck_sales_invoices_bill_type", "bill_type in ('cash', 'credit', 'wholesale', 'retail', 'exhibition-sale', 'online-order')");
                    table.CheckConstraint("ck_sales_invoices_invoice_type", "invoice_type in ('b2b', 'b2c')");
                    table.CheckConstraint("ck_sales_invoices_round_off", "round_off >= -0.50 and round_off <= 0.50");
                    table.CheckConstraint("ck_sales_invoices_source", "source in ('web', 'sync')");
                    table.CheckConstraint("ck_sales_invoices_status", "status in ('issued', 'cancelled')");
                    table.CheckConstraint("ck_sales_invoices_supply_type", "supply_type in ('intra-state', 'inter-state')");
                    table.CheckConstraint("ck_sales_invoices_total", "grand_total >= 0");
                    table.CheckConstraint("ck_sales_invoices_walk_in", "customer_id is not null or bill_type in ('cash', 'retail', 'exhibition-sale')");
                    table.ForeignKey(
                        name: "fk_sales_invoices_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoices_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoices_gst_states_buyer_state_code",
                        column: x => x.buyer_state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoices_gst_states_place_of_supply_state_code",
                        column: x => x.place_of_supply_state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoices_gst_states_seller_state_code",
                        column: x => x.seller_state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoices_gst_states_ship_to_state_code",
                        column: x => x.ship_to_state_code,
                        principalTable: "gst_states",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_invoice_charges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<short>(type: "smallint", nullable: false),
                    label = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    cgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    sgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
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
                    table.PrimaryKey("pk_sales_invoice_charges", x => x.id);
                    table.CheckConstraint("ck_sales_invoice_charges_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_sales_invoice_charges_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoice_charges_sales_invoices_sales_invoice_id",
                        column: x => x.sales_invoice_id,
                        principalTable: "sales_invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sales_invoice_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<short>(type: "smallint", nullable: false),
                    request_line_index = table.Column<short>(type: "smallint", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    mrp = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    item_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    hsn_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    discount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_type = table.Column<string>(type: "text", nullable: false),
                    taxable = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    cgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    sgst_rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    returned_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    delivery_challan_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sales_invoice_lines", x => x.id);
                    table.CheckConstraint("ck_sales_invoice_lines_quantity", "quantity > 0 and rate >= 0 and discount >= 0 and taxable >= 0");
                    table.CheckConstraint("ck_sales_invoice_lines_returned", "returned_qty >= 0 and returned_qty <= quantity");
                    table.CheckConstraint("ck_sales_invoice_lines_tax_type", "tax_type in ('taxable', 'nil-rated', 'exempt', 'zero-rated')");
                    table.ForeignKey(
                        name: "fk_sales_invoice_lines_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoice_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoice_lines_sales_invoices_sales_invoice_id",
                        column: x => x.sales_invoice_id,
                        principalTable: "sales_invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sales_invoice_lines_stock_batches_stock_batch_id",
                        column: x => x.stock_batch_id,
                        principalTable: "stock_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sales_invoice_lines_stock_items_stock_item_id",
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
                    { "customer_receipts", new[] { "view", "create" }, "Customer receipts", 22 },
                    { "customers", new[] { "view", "create", "edit" }, "Customers", 20 },
                    { "delivery_challans", new[] { "view", "create", "edit" }, "Delivery challans", 24 },
                    { "sales_invoices", new[] { "view", "create", "edit" }, "Sales invoices", 21 },
                    { "sales_returns", new[] { "view", "create" }, "Sales returns", 23 }
                });

            migrationBuilder.InsertData(
                table: "admin_role_permissions",
                columns: new[] { "action", "admin_role_id", "module_code", "created_at", "created_by", "updated_at", "updated_by" },
                values: new object[,]
                {
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "customer_receipts", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "customer_receipts", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "customers", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "customers", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "customers", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "delivery_challans", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "delivery_challans", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "delivery_challans", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "sales_invoices", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "sales_invoices", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "sales_invoices", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "create", new Guid("01900000-0000-7000-8000-000000000001"), "sales_returns", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { "view", new Guid("01900000-0000-7000-8000-000000000001"), "sales_returns", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null }
                });

            migrationBuilder.CreateIndex(
                name: "ix_customers_company_mobile",
                table: "customers",
                columns: new[] { "company_id", "mobile" },
                filter: "mobile is not null");

            migrationBuilder.CreateIndex(
                name: "ix_customers_shipping_state_code",
                table: "customers",
                column: "shipping_state_code");

            migrationBuilder.CreateIndex(
                name: "ix_customers_state_code",
                table: "customers",
                column: "state_code");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_charges_company_id",
                table: "sales_invoice_charges",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_charges_sales_invoice_id",
                table: "sales_invoice_charges",
                column: "sales_invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_lines_company_id",
                table: "sales_invoice_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_lines_invoice",
                table: "sales_invoice_lines",
                columns: new[] { "sales_invoice_id", "line_no" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_lines_product_id",
                table: "sales_invoice_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_lines_stock_batch_id",
                table: "sales_invoice_lines",
                column: "stock_batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoice_lines_stock_item_id",
                table: "sales_invoice_lines",
                column: "stock_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_buyer_state_code",
                table: "sales_invoices",
                column: "buyer_state_code");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_company_customer_date",
                table: "sales_invoices",
                columns: new[] { "company_id", "customer_id", "invoice_date", "id" },
                filter: "customer_id is not null");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_company_date",
                table: "sales_invoices",
                columns: new[] { "company_id", "invoice_date", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_customer_id",
                table: "sales_invoices",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_place_of_supply_state_code",
                table: "sales_invoices",
                column: "place_of_supply_state_code");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_seller_state_code",
                table: "sales_invoices",
                column: "seller_state_code");

            migrationBuilder.CreateIndex(
                name: "ix_sales_invoices_ship_to_state_code",
                table: "sales_invoices",
                column: "ship_to_state_code");

            migrationBuilder.CreateIndex(
                name: "ux_sales_invoices_company_client",
                table: "sales_invoices",
                columns: new[] { "company_id", "client_id" },
                unique: true,
                filter: "client_id is not null");

            migrationBuilder.CreateIndex(
                name: "ux_sales_invoices_company_number",
                table: "sales_invoices",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.Sql(SchemaSql.Sales);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaSql.DropSalesData);

            migrationBuilder.DropTable(
                name: "sales_invoice_charges");

            migrationBuilder.DropTable(
                name: "sales_invoice_lines");

            migrationBuilder.DropTable(
                name: "sales_invoices");

            migrationBuilder.DropTable(
                name: "customers");

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "customer_receipts" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "customer_receipts" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "customers" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "customers" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "customers" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "delivery_challans" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "delivery_challans" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "delivery_challans" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "sales_invoices" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "edit", new Guid("01900000-0000-7000-8000-000000000001"), "sales_invoices" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "sales_invoices" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "create", new Guid("01900000-0000-7000-8000-000000000001"), "sales_returns" });

            migrationBuilder.DeleteData(
                table: "admin_role_permissions",
                keyColumns: new[] { "action", "admin_role_id", "module_code" },
                keyValues: new object[] { "view", new Guid("01900000-0000-7000-8000-000000000001"), "sales_returns" });

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "customer_receipts");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "customers");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "delivery_challans");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "sales_invoices");

            migrationBuilder.DeleteData(
                table: "modules",
                keyColumn: "code",
                keyValue: "sales_returns");
        }
    }
}
