using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Ms14ComplianceSeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "compliance_profiles",
                keyColumn: "code",
                keyValue: "food",
                column: "fields",
                value: "[{\"code\":\"vegStatus\",\"label\":\"Vegetarian or non-vegetarian\",\"type\":\"choice\",\"required\":true,\"choices\":[\"Vegetarian\",\"Non-vegetarian\"]},\n {\"code\":\"ingredients\",\"label\":\"Ingredients\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"nutrition\",\"label\":\"Nutrition per 100 g or 100 ml\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"allergens\",\"label\":\"Allergens\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"storage\",\"label\":\"Storage and usage instructions\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"manufacturer\",\"label\":\"Manufacturer or packer name and address\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"genericName\",\"label\":\"Generic name\",\"type\":\"text\",\"required\":true},\n {\"code\":\"netQuantity\",\"label\":\"Net quantity\",\"type\":\"text\",\"required\":true},\n {\"code\":\"consumerCare\",\"label\":\"Consumer care contact\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"countryOfOrigin\",\"label\":\"Country of origin (imports)\",\"type\":\"text\",\"required\":false}]");

            migrationBuilder.UpdateData(
                table: "compliance_profiles",
                keyColumn: "code",
                keyValue: "packaged",
                column: "fields",
                value: "[{\"code\":\"manufacturer\",\"label\":\"Manufacturer or packer name and address\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"genericName\",\"label\":\"Generic name\",\"type\":\"text\",\"required\":true},\n {\"code\":\"netQuantity\",\"label\":\"Net quantity\",\"type\":\"text\",\"required\":true},\n {\"code\":\"consumerCare\",\"label\":\"Consumer care contact\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"countryOfOrigin\",\"label\":\"Country of origin (imports)\",\"type\":\"text\",\"required\":false},\n {\"code\":\"dimensions\",\"label\":\"Dimensions\",\"type\":\"text\",\"required\":false}]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "compliance_profiles",
                keyColumn: "code",
                keyValue: "food",
                column: "fields",
                value: "[{\"code\":\"vegStatus\",\"label\":\"Vegetarian or non-vegetarian\",\"type\":\"choice\",\"required\":true,\"choices\":[\"Vegetarian\",\"Non-vegetarian\"]},\n {\"code\":\"ingredients\",\"label\":\"Ingredients\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"nutrition\",\"label\":\"Nutrition per 100 g or 100 ml\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"allergens\",\"label\":\"Allergens\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"storage\",\"label\":\"Storage and usage instructions\",\"type\":\"long-text\",\"required\":true}]");

            migrationBuilder.UpdateData(
                table: "compliance_profiles",
                keyColumn: "code",
                keyValue: "packaged",
                column: "fields",
                value: "[{\"code\":\"manufacturer\",\"label\":\"Manufacturer or packer name and address\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"genericName\",\"label\":\"Generic name\",\"type\":\"text\",\"required\":true},\n {\"code\":\"netQuantity\",\"label\":\"Net quantity\",\"type\":\"text\",\"required\":true},\n {\"code\":\"consumerCare\",\"label\":\"Consumer care contact\",\"type\":\"long-text\",\"required\":true},\n {\"code\":\"countryOfOrigin\",\"label\":\"Country of origin (imports)\",\"type\":\"text\",\"required\":false}]");
        }
    }
}
