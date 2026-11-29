using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Subscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "changed_by",
                table: "company_status_history",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "company_status_history",
                type: "text",
                nullable: false,
                defaultValue: "manual");

            migrationBuilder.CreateTable(
                name: "job_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    succeeded = table.Column<bool>(type: "boolean", nullable: false),
                    counts = table.Column<string>(type: "jsonb", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    plan_type = table.Column<string>(type: "text", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plans", x => x.id);
                    table.CheckConstraint("ck_plans_plan_type", "plan_type in ('inventory', 'inventory_ecommerce')");
                });

            migrationBuilder.CreateTable(
                name: "plan_cycles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cycle = table.Column<string>(type: "text", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    trial_days = table.Column<int>(type: "integer", nullable: false),
                    grace_days = table.Column<int>(type: "integer", nullable: false),
                    max_staff = table.Column<int>(type: "integer", nullable: true),
                    max_products = table.Column<int>(type: "integer", nullable: true),
                    max_orders_per_month = table.Column<int>(type: "integer", nullable: true),
                    api_requests_per_minute = table.Column<int>(type: "integer", nullable: true),
                    ecommerce = table.Column<bool>(type: "boolean", nullable: false),
                    modules = table.Column<string[]>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plan_cycles", x => x.id);
                    table.CheckConstraint("ck_plan_cycles_cycle", "cycle in ('weekly', 'monthly', 'yearly')");
                    table.CheckConstraint("ck_plan_cycles_days", "trial_days >= 0 and grace_days >= 0");
                    table.CheckConstraint("ck_plan_cycles_price", "price >= 0");
                    table.ForeignKey(
                        name: "fk_plan_cycles_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subscriptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cycle = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    grace_days = table.Column<int>(type: "integer", nullable: false),
                    max_staff = table.Column<int>(type: "integer", nullable: true),
                    max_products = table.Column<int>(type: "integer", nullable: true),
                    max_orders_per_month = table.Column<int>(type: "integer", nullable: true),
                    api_requests_per_minute = table.Column<int>(type: "integer", nullable: true),
                    ecommerce = table.Column<bool>(type: "boolean", nullable: false),
                    modules = table.Column<string[]>(type: "text[]", nullable: false),
                    paused_on = table.Column<DateOnly>(type: "date", nullable: true),
                    cancel_at_end = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subscriptions", x => x.id);
                    table.CheckConstraint("ck_subscriptions_cycle", "cycle in ('weekly', 'monthly', 'yearly')");
                    table.CheckConstraint("ck_subscriptions_grace_days", "grace_days >= 0");
                    table.CheckConstraint("ck_subscriptions_price", "price >= 0");
                    table.CheckConstraint("ck_subscriptions_status", "status in ('trial', 'active', 'grace', 'expired', 'paused', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_subscriptions_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_subscriptions_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subscription_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    from_status = table.Column<string>(type: "text", nullable: true),
                    to_status = table.Column<string>(type: "text", nullable: false),
                    details = table.Column<string>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subscription_events", x => x.id);
                    table.CheckConstraint("ck_subscription_events_from", "from_status in ('trial', 'active', 'grace', 'expired', 'paused', 'cancelled')");
                    table.CheckConstraint("ck_subscription_events_to", "to_status in ('trial', 'active', 'grace', 'expired', 'paused', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_subscription_events_companies_company_id",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_subscription_events_subscriptions_subscription_id",
                        column: x => x.subscription_id,
                        principalTable: "subscriptions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_company_status_history_source",
                table: "company_status_history",
                sql: "source in ('manual', 'subscription', 'offboarding')");

            migrationBuilder.CreateIndex(
                name: "ix_job_runs_job_started",
                table: "job_runs",
                columns: new[] { "job", "started_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ux_plan_cycles_plan_cycle",
                table: "plan_cycles",
                columns: new[] { "plan_id", "cycle" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_subscription_events_company_occurred",
                table: "subscription_events",
                columns: new[] { "company_id", "occurred_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_subscription_events_subscription_id",
                table: "subscription_events",
                column: "subscription_id");

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_company_created",
                table: "subscriptions",
                columns: new[] { "company_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_plan_id",
                table: "subscriptions",
                column: "plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_status_end",
                table: "subscriptions",
                columns: new[] { "status", "end_date" });

            migrationBuilder.CreateIndex(
                name: "ux_subscriptions_company_current",
                table: "subscriptions",
                column: "company_id",
                unique: true,
                filter: "status in ('trial', 'active', 'grace', 'paused')");

            // Objects the model cannot describe, and the rights of BE-064 for the new tables.
            migrationBuilder.Sql(SchemaSql.PlanNameIndex);
            migrationBuilder.Sql(SchemaSql.SubscriptionGrants);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_runs");

            migrationBuilder.DropTable(
                name: "plan_cycles");

            migrationBuilder.DropTable(
                name: "subscription_events");

            migrationBuilder.DropTable(
                name: "subscriptions");

            migrationBuilder.DropTable(
                name: "plans");

            migrationBuilder.DropCheckConstraint(
                name: "ck_company_status_history_source",
                table: "company_status_history");

            migrationBuilder.DropColumn(
                name: "source",
                table: "company_status_history");

            migrationBuilder.AlterColumn<Guid>(
                name: "changed_by",
                table: "company_status_history",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
