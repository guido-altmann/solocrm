using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SoloCrm.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPropertyDefinitions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<NpgsqlTsVector>(
            name: "search_vector",
            table: "organizations",
            type: "tsvector",
            nullable: true,
            computedColumnSql: "setweight(to_tsvector('simple', coalesce(name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(website, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B') || setweight(to_tsvector('simple', coalesce(city, '')), 'B') || setweight(jsonb_to_tsvector('simple', custom_properties, '[\"string\", \"numeric\"]'), 'C')",
            stored: true,
            oldClrType: typeof(NpgsqlTsVector),
            oldType: "tsvector",
            oldNullable: true,
            oldComputedColumnSql: "setweight(to_tsvector('simple', coalesce(name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(website, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B') || setweight(to_tsvector('simple', coalesce(city, '')), 'B')",
            oldStored: true);

        migrationBuilder.AlterColumn<NpgsqlTsVector>(
            name: "search_vector",
            table: "opportunities",
            type: "tsvector",
            nullable: true,
            computedColumnSql: "setweight(to_tsvector('simple', coalesce(title, '')), 'A') || setweight(jsonb_to_tsvector('simple', custom_properties, '[\"string\", \"numeric\"]'), 'C')",
            stored: true,
            oldClrType: typeof(NpgsqlTsVector),
            oldType: "tsvector",
            oldNullable: true,
            oldComputedColumnSql: "setweight(to_tsvector('simple', coalesce(title, '')), 'A')",
            oldStored: true);

        migrationBuilder.AlterColumn<NpgsqlTsVector>(
            name: "search_vector",
            table: "contacts",
            type: "tsvector",
            nullable: true,
            computedColumnSql: "setweight(to_tsvector('simple', coalesce(first_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(last_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(email::text, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B') || setweight(jsonb_to_tsvector('simple', custom_properties, '[\"string\", \"numeric\"]'), 'C')",
            stored: true,
            oldClrType: typeof(NpgsqlTsVector),
            oldType: "tsvector",
            oldNullable: true,
            oldComputedColumnSql: "setweight(to_tsvector('simple', coalesce(first_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(last_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(email::text, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B')",
            oldStored: true);

        migrationBuilder.CreateTable(
            name: "property_definitions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                entity_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                label = table.Column<string>(type: "citext", nullable: false),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                options = table.Column<string[]>(type: "text[]", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_system = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_property_definitions", x => x.id);
                table.CheckConstraint("ck_property_definitions_label_length", "char_length(label) <= 100");
            });

        migrationBuilder.InsertData(
            table: "property_definitions",
            columns: new[] { "id", "created_at", "entity_type", "is_system", "key", "label", "options", "sort_order", "type", "updated_at" },
            values: new object[,]
            {
                { new Guid("0199a000-0000-7000-8001-000000000001"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Contact", true, "HubSpotRecordId", "HubSpot-ID", new string[0], 0, "Text", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                { new Guid("0199a000-0000-7000-8001-000000000002"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Organization", true, "LegalForm", "Rechtsform", new string[0], 0, "Text", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                { new Guid("0199a000-0000-7000-8001-000000000003"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Organization", true, "RegisterCourt", "Registergericht", new string[0], 1, "Text", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                { new Guid("0199a000-0000-7000-8001-000000000004"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Organization", true, "RegisterNumber", "Registernummer", new string[0], 2, "Text", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                { new Guid("0199a000-0000-7000-8001-000000000005"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Organization", true, "ManagingDirectors", "Geschäftsführung", new string[0], 3, "LongText", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                { new Guid("0199a000-0000-7000-8001-000000000006"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Organization", true, "VatId", "USt-IdNr.", new string[0], 4, "Text", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                { new Guid("0199a000-0000-7000-8001-000000000007"), new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Organization", true, "HubSpotRecordId", "HubSpot-ID", new string[0], 5, "Text", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
            });

        migrationBuilder.CreateIndex(
            name: "ix_organizations_custom_properties",
            table: "organizations",
            column: "custom_properties")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "ix_opportunities_custom_properties",
            table: "opportunities",
            column: "custom_properties")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "ix_contacts_custom_properties",
            table: "contacts",
            column: "custom_properties")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "ix_property_definitions_entity_type_key",
            table: "property_definitions",
            columns: new[] { "entity_type", "key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_property_definitions_entity_type_label",
            table: "property_definitions",
            columns: new[] { "entity_type", "label" },
            unique: true);

        migrationBuilder.Sql(DefineExistingKeys);
    }

    /// <summary>
    /// A text definition, labeled with the key, for every key in existing values that is not a system property (SPEC
    /// 2.7), appended after the system properties in key order. Keys that break the key pattern or clash with another
    /// key or label regardless of case stay without definition (of keys differing only in case, the first in byte order
    /// wins); their values are ignored. PostgreSQL 17 has no
    /// uuidv7(): the id takes the millisecond timestamp in its first 48 bits and the version bits 0111.
    /// </summary>
    private const string DefineExistingKeys = """
        INSERT INTO property_definitions (id, entity_type, key, label, type, options, sort_order, is_system, created_at, updated_at)
        SELECT encode(set_bit(set_bit(overlay(uuid_send(gen_random_uuid())
                   PLACING substring(int8send(floor(extract(epoch FROM clock_timestamp()) * 1000)::bigint) FROM 3)
                   FROM 1 FOR 6), 52, 1), 53, 1), 'hex')::uuid,
               k.entity_type, k.key, k.key, 'Text', ARRAY[]::text[],
               (SELECT coalesce(max(d.sort_order), -1) FROM property_definitions d WHERE d.entity_type = k.entity_type)
                   + row_number() OVER (PARTITION BY k.entity_type ORDER BY k.key COLLATE "C"),
               false, now(), now()
        FROM (
            SELECT DISTINCT ON (entity_type, lower(key)) entity_type, key
            FROM (
                SELECT 'Contact' AS entity_type, jsonb_object_keys(custom_properties) AS key FROM contacts
                UNION SELECT 'Organization', jsonb_object_keys(custom_properties) FROM organizations
                UNION SELECT 'Opportunity', jsonb_object_keys(custom_properties) FROM opportunities
            ) used
            WHERE key ~ '^[a-zA-Z][a-zA-Z0-9]{0,49}$'
            ORDER BY entity_type, lower(key), key COLLATE "C"
        ) k
        WHERE NOT EXISTS (
            SELECT 1 FROM property_definitions d
            WHERE d.entity_type = k.entity_type AND (lower(d.key) = lower(k.key) OR d.label = k.key::citext));
        """;

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "property_definitions");

        migrationBuilder.DropIndex(
            name: "ix_organizations_custom_properties",
            table: "organizations");

        migrationBuilder.DropIndex(
            name: "ix_opportunities_custom_properties",
            table: "opportunities");

        migrationBuilder.DropIndex(
            name: "ix_contacts_custom_properties",
            table: "contacts");

        migrationBuilder.AlterColumn<NpgsqlTsVector>(
            name: "search_vector",
            table: "organizations",
            type: "tsvector",
            nullable: true,
            computedColumnSql: "setweight(to_tsvector('simple', coalesce(name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(website, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B') || setweight(to_tsvector('simple', coalesce(city, '')), 'B')",
            stored: true,
            oldClrType: typeof(NpgsqlTsVector),
            oldType: "tsvector",
            oldNullable: true,
            oldComputedColumnSql: "setweight(to_tsvector('simple', coalesce(name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(website, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B') || setweight(to_tsvector('simple', coalesce(city, '')), 'B') || setweight(jsonb_to_tsvector('simple', custom_properties, '[\"string\", \"numeric\"]'), 'C')",
            oldStored: true);

        migrationBuilder.AlterColumn<NpgsqlTsVector>(
            name: "search_vector",
            table: "opportunities",
            type: "tsvector",
            nullable: true,
            computedColumnSql: "setweight(to_tsvector('simple', coalesce(title, '')), 'A')",
            stored: true,
            oldClrType: typeof(NpgsqlTsVector),
            oldType: "tsvector",
            oldNullable: true,
            oldComputedColumnSql: "setweight(to_tsvector('simple', coalesce(title, '')), 'A') || setweight(jsonb_to_tsvector('simple', custom_properties, '[\"string\", \"numeric\"]'), 'C')",
            oldStored: true);

        migrationBuilder.AlterColumn<NpgsqlTsVector>(
            name: "search_vector",
            table: "contacts",
            type: "tsvector",
            nullable: true,
            computedColumnSql: "setweight(to_tsvector('simple', coalesce(first_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(last_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(email::text, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B')",
            stored: true,
            oldClrType: typeof(NpgsqlTsVector),
            oldType: "tsvector",
            oldNullable: true,
            oldComputedColumnSql: "setweight(to_tsvector('simple', coalesce(first_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(last_name, '')), 'A') || setweight(to_tsvector('simple', coalesce(regexp_replace(email::text, '[@./:?#=&_+-]+', ' ', 'g'), '')), 'B') || setweight(jsonb_to_tsvector('simple', custom_properties, '[\"string\", \"numeric\"]'), 'C')",
            oldStored: true);
    }
}
