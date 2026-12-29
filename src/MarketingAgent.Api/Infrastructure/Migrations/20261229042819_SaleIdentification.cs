using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketingAgent.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SaleIdentification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalReference",
                table: "Ledger",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MarketSource",
                table: "Ledger",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedReference",
                table: "Ledger",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TransactionDate",
                table: "Ledger",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_MarketSource_NormalizedReference",
                table: "Ledger",
                columns: new[] { "MarketSource", "NormalizedReference" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ledger_MarketSource_NormalizedReference",
                table: "Ledger");

            migrationBuilder.DropColumn(
                name: "ExternalReference",
                table: "Ledger");

            migrationBuilder.DropColumn(
                name: "MarketSource",
                table: "Ledger");

            migrationBuilder.DropColumn(
                name: "NormalizedReference",
                table: "Ledger");

            migrationBuilder.DropColumn(
                name: "TransactionDate",
                table: "Ledger");
        }
    }
}
