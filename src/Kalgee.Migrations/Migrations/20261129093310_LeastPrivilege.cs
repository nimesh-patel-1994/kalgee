using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kalgee.Migrations.Migrations
{
    /// <summary>
    /// Grants of the application and purge roles (BE-064, SEC-BE-009). No schema change. The roles themselves come from
    /// <c>ops/db/roles.sql</c>, which runs first; without them the migration fails naming the missing role.
    /// </summary>
    public partial class LeastPrivilege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaSql.LeastPrivilege);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // CREATE on the schema is not given back to PUBLIC: PostgreSQL 15 and later never grant it.
            migrationBuilder.Sql(SchemaSql.RevokeLeastPrivilege);
        }
    }
}
