using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms14ApprovalNotifications : Migration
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
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_preferences_type",
                table: "notification_preferences",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided')");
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

            // The old CHECKs cannot hold rows of the approval types, so rolling back removes them.
            migrationBuilder.Sql(
                "delete from notifications where type in ('approval-requested', 'approval-decided'); "
                + "delete from notification_preferences where type in ('approval-requested', 'approval-decided');");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                table: "notifications",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_preferences_type",
                table: "notification_preferences",
                sql: "type in ('subscription-expiring', 'subscription-expired', 'payment-received')");
        }
    }
}
