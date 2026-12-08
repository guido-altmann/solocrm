using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoloCrm.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddActivitySummaries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "activity_summaries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                opportunity_id = table.Column<Guid>(type: "uuid", nullable: true),
                text = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                source_fingerprint = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                activity_count = table.Column<int>(type: "integer", nullable: false),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                input_tokens = table.Column<long>(type: "bigint", nullable: true),
                output_tokens = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_activity_summaries", x => x.id);
                table.CheckConstraint("ck_activity_summaries_exactly_one_record", "num_nonnulls(contact_id, organization_id, opportunity_id) = 1");
                table.ForeignKey(
                    name: "fk_activity_summaries_contacts_contact_id",
                    column: x => x.contact_id,
                    principalTable: "contacts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_activity_summaries_opportunities_opportunity_id",
                    column: x => x.opportunity_id,
                    principalTable: "opportunities",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_activity_summaries_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_activity_summaries_contact_id",
            table: "activity_summaries",
            column: "contact_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_activity_summaries_opportunity_id",
            table: "activity_summaries",
            column: "opportunity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_activity_summaries_organization_id",
            table: "activity_summaries",
            column: "organization_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "activity_summaries");
    }
}
