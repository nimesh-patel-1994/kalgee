using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms14StockAlertNotification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_preferences_type",
                table: "notification_preferences");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                table: "notifications",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided', 'stock-alerts')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_preferences_type",
                table: "notification_preferences",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided', 'stock-alerts')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_preferences_type",
                table: "notification_preferences");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                table: "notifications",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_preferences_type",
                table: "notification_preferences",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided')");
        }
    }
}
