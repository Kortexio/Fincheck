using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fincheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBankExternalAccountAndDocumentStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContentHash",
                table: "Documents",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StoragePath",
                table: "Documents",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalAccountId",
                table: "BankAccounts",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Documents_TenantId_ContentHash",
                table: "Documents",
                columns: new[] { "TenantId", "ContentHash" });

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_TenantId_ExternalAccountId",
                table: "BankAccounts",
                columns: new[] { "TenantId", "ExternalAccountId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Documents_TenantId_ContentHash",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_BankAccounts_TenantId_ExternalAccountId",
                table: "BankAccounts");

            migrationBuilder.DropColumn(
                name: "ContentHash",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "StoragePath",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "ExternalAccountId",
                table: "BankAccounts");
        }
    }
}
