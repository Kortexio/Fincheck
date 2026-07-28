using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fincheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveCompanyProfileToCompanies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Companies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LegalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Nif = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AddressLine = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PostalCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ContactEmail = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Companies_TenantId",
                table: "Companies",
                column: "TenantId",
                unique: true);

            // Copy existing PME profile from Tenants before dropping columns.
            if (migrationBuilder.ActiveProvider?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
            {
                migrationBuilder.Sql(
                    """
                    INSERT INTO "Companies" ("Id", "TenantId", "Name", "LegalName", "Nif", "AddressLine", "City", "PostalCode", "Country", "Phone", "ContactEmail")
                    SELECT gen_random_uuid(), t."Id", t."Name", t."LegalName", t."Nif", t."AddressLine", t."City", t."PostalCode", t."Country", t."Phone", t."ContactEmail"
                    FROM "Tenants" t
                    WHERE NOT EXISTS (SELECT 1 FROM "Companies" c WHERE c."TenantId" = t."Id")
                    """);
            }
            else
            {
                migrationBuilder.Sql(
                    """
                    INSERT INTO "Companies" ("Id", "TenantId", "Name", "LegalName", "Nif", "AddressLine", "City", "PostalCode", "Country", "Phone", "ContactEmail")
                    SELECT lower(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(6))),
                           t."Id", t."Name", t."LegalName", t."Nif", t."AddressLine", t."City", t."PostalCode", t."Country", t."Phone", t."ContactEmail"
                    FROM "Tenants" t
                    WHERE NOT EXISTS (SELECT 1 FROM "Companies" c WHERE c."TenantId" = t."Id")
                    """);
            }

            migrationBuilder.DropColumn(
                name: "AddressLine",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "City",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "ContactEmail",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "LegalName",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Nif",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "PostalCode",
                table: "Tenants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AddressLine",
                table: "Tenants",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "Tenants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactEmail",
                table: "Tenants",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "Tenants",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalName",
                table: "Tenants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Nif",
                table: "Tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Tenants",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PostalCode",
                table: "Tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "Tenants" t
                SET
                  "LegalName" = c."LegalName",
                  "Nif" = c."Nif",
                  "AddressLine" = c."AddressLine",
                  "City" = c."City",
                  "PostalCode" = c."PostalCode",
                  "Country" = c."Country",
                  "Phone" = c."Phone",
                  "ContactEmail" = c."ContactEmail"
                FROM "Companies" c
                WHERE c."TenantId" = t."Id"
                """);

            migrationBuilder.DropTable(
                name: "Companies");
        }
    }
}
