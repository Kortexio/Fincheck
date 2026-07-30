using Fincheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fincheck.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FincheckDbContext))]
[Migration("20260730200000_AddCompanyEntityType")]
public partial class AddCompanyEntityType : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "EntityType",
            table: "Companies",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EntityType",
            table: "Companies");
    }
}
