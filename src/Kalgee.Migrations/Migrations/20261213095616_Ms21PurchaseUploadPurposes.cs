using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms21PurchaseUploadPurposes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_files_purpose",
                table: "files");

            migrationBuilder.AddCheckConstraint(
                name: "ck_files_purpose",
                table: "files",
                sql: "purpose in ('avatar', 'company-logo', 'product-image', 'label-design', 'delivery-photo', 'purchase-bill')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_files_purpose",
                table: "files");

            migrationBuilder.AddCheckConstraint(
                name: "ck_files_purpose",
                table: "files",
                sql: "purpose in ('avatar', 'company-logo', 'product-image', 'label-design')");
        }
    }
}
