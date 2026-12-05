using System;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class PlatformAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "announcements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_announcements", x => x.id);
                    table.CheckConstraint("ck_announcements_kind", "kind in ('announcement', 'maintenance')");
                    table.CheckConstraint("ck_announcements_window", "ends_at is null or ends_at > starts_at");
                });

            migrationBuilder.CreateTable(
                name: "compliance_profiles",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    fields = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_compliance_profiles", x => x.code);
                    table.CheckConstraint("ck_compliance_profiles_code", "code in ('food', 'packaged', 'other')");
                });

            migrationBuilder.CreateTable(
                name: "announcement_dismissals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    announcement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dismissed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_announcement_dismissals", x => x.id);
                    table.ForeignKey(
                        name: "fk_announcement_dismissals_announcements_announcement_id",
                        column: x => x.announcement_id,
                        principalTable: "announcements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_announcement_dismissals_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "global_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    profile_code = table.Column<string>(type: "text", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_global_categories", x => x.id);
                    table.ForeignKey(
                        name: "fk_global_categories_compliance_profiles_profile_code",
                        column: x => x.profile_code,
                        principalTable: "compliance_profiles",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_global_categories_global_categories_parent_id",
                        column: x => x.parent_id,
                        principalTable: "global_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "compliance_profiles",
                columns: new[] { "code", "fields", "name" },
                values: new object[,]
                {
                    { "food", "[{\"code\":\"vegStatus\",\"label\":\"Vegetarian or non-vegetarian\",\"type\":\"choice\",\"required\":true,\"choices\":[\"Vegetarian\",\"Non-vegetarian\"]},\n {\"code\":\"ingredients\",\"label\":\"Ingredients\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"nutrition\",\"label\":\"Nutrition per 100 g or 100 ml\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"allergens\",\"label\":\"Allergens\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"storage\",\"label\":\"Storage and usage instructions\",\"type\":\"long-text\",\"required\":true}]", "Food (FSSAI)" },
                    { "other", "[]", "Other" },
                    { "packaged", "[{\"code\":\"manufacturer\",\"label\":\"Manufacturer or packer name and address\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"genericName\",\"label\":\"Generic name\",\"type\":\"text\",\"required\":true},\n {\"code\":\"netQuantity\",\"label\":\"Net quantity\",\"type\":\"text\",\"required\":true},\n {\"code\":\"consumerCare\",\"label\":\"Consumer care contact\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"countryOfOrigin\",\"label\":\"Country of origin (imports)\",\"type\":\"text\",\"required\":false}]", "Packaged goods (Legal Metrology)" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_actor_kind_occurred",
                table: "audit_log",
                columns: new[] { "actor_role_kind", "occurred_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_announcement_dismissals_announcement_id",
                table: "announcement_dismissals",
                column: "announcement_id");

            migrationBuilder.CreateIndex(
                name: "ux_announcement_dismissals",
                table: "announcement_dismissals",
                columns: new[] { "user_id", "announcement_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_announcements_window",
                table: "announcements",
                columns: new[] { "starts_at", "ends_at" });

            migrationBuilder.CreateIndex(
                name: "ix_global_categories_parent_id",
                table: "global_categories",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_global_categories_profile_code",
                table: "global_categories",
                column: "profile_code");

            migrationBuilder.Sql(SchemaSql.GlobalCategoryNameIndex);
            migrationBuilder.Sql(SchemaSql.PlatformAdministrationGrants);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "announcement_dismissals");

            migrationBuilder.DropTable(
                name: "global_categories");

            migrationBuilder.DropTable(
                name: "announcements");

            migrationBuilder.DropTable(
                name: "compliance_profiles");

            migrationBuilder.DropIndex(
                name: "ix_audit_log_actor_kind_occurred",
                table: "audit_log");
        }
    }
}
