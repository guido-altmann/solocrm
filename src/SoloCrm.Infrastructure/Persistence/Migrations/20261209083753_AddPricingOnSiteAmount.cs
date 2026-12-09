using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoloCrm.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPricingOnSiteAmount : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "pricing_on_site_amount",
            table: "opportunities",
            type: "numeric(12,2)",
            precision: 12,
            scale: 2,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_opportunities_pricing_on_site_amount",
            table: "opportunities",
            sql: "pricing_on_site_amount > 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_opportunities_pricing_on_site_amount",
            table: "opportunities");

        migrationBuilder.DropColumn(
            name: "pricing_on_site_amount",
            table: "opportunities");
    }
}
