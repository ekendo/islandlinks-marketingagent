using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketingAgent.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CampaignApprovalWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ApprovalSnapshot_CampaignId",
                table: "ApprovalSnapshot");

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "Campaign",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ExceptionReason",
                table: "ApprovalSnapshot",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "ApprovalSnapshot",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "SellerAgreement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Seller = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<string>(type: "TEXT", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", nullable: false),
                    CommissionBps = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SellerAgreement", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalSnapshot_CampaignId_Revision",
                table: "ApprovalSnapshot",
                columns: new[] { "CampaignId", "Revision" },
                unique: true,
                filter: "\"Revision\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_SellerAgreement_Seller_Version",
                table: "SellerAgreement",
                columns: new[] { "Seller", "Version" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE TRIGGER SellerAgreement_NoUpdate BEFORE UPDATE ON SellerAgreement
                BEGIN SELECT RAISE(ABORT, 'Immutable agreement'); END;
                CREATE TRIGGER SellerAgreement_NoDelete BEFORE DELETE ON SellerAgreement
                BEGIN SELECT RAISE(ABORT, 'Immutable agreement'); END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SellerAgreement");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalSnapshot_CampaignId_Revision",
                table: "ApprovalSnapshot");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Campaign");

            migrationBuilder.DropColumn(
                name: "ExceptionReason",
                table: "ApprovalSnapshot");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "ApprovalSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalSnapshot_CampaignId",
                table: "ApprovalSnapshot",
                column: "CampaignId");
        }
    }
}
