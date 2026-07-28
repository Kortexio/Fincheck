using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fincheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiInsightQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Confidence",
                table: "AiInsights",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 70m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DismissedAt",
                table: "AiInsights",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FactsJson",
                table: "AiInsights",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "AiInsights",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_AiInsights_TenantId_Status",
                table: "AiInsights",
                columns: new[] { "TenantId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AiInsights_TenantId_Status",
                table: "AiInsights");

            migrationBuilder.DropColumn(
                name: "Confidence",
                table: "AiInsights");

            migrationBuilder.DropColumn(
                name: "DismissedAt",
                table: "AiInsights");

            migrationBuilder.DropColumn(
                name: "FactsJson",
                table: "AiInsights");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "AiInsights");
        }
    }
}
