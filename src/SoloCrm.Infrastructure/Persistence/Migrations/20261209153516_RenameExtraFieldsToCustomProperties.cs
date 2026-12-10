using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoloCrm.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class RenameExtraFieldsToCustomProperties : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "extra_fields",
            table: "organizations",
            newName: "custom_properties");

        migrationBuilder.RenameColumn(
            name: "extra_fields",
            table: "opportunities",
            newName: "custom_properties");

        migrationBuilder.RenameColumn(
            name: "extra_fields",
            table: "contacts",
            newName: "custom_properties");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "custom_properties",
            table: "organizations",
            newName: "extra_fields");

        migrationBuilder.RenameColumn(
            name: "custom_properties",
            table: "opportunities",
            newName: "extra_fields");

        migrationBuilder.RenameColumn(
            name: "custom_properties",
            table: "contacts",
            newName: "extra_fields");
    }
}
