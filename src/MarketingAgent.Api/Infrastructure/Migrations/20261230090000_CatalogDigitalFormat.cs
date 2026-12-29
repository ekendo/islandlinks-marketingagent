using Microsoft.EntityFrameworkCore.Migrations;

namespace MarketingAgent.Api.Infrastructure.Migrations;

public partial class CatalogDigitalFormat : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("DigitalFormat", "Products", "TEXT", nullable: true);
        migrationBuilder.Sql("UPDATE Products SET DigitalFormat = 'software' WHERE Kind = 'software';");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("DigitalFormat", "Products");
    }
}
