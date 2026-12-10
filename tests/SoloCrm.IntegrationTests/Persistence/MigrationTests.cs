using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Infrastructure.Persistence.Seeding;
using SoloCrm.IntegrationTests.Web;

namespace SoloCrm.IntegrationTests.Persistence;

/// <summary>Migrations that transform existing data.</summary>
[Trait("Category", "Integration")]
public sealed class MigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddOpportunityReceivedOn_ExistingOpportunity_ReceivedOnIsLocalCreationDate()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"migration_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var db = CrmWebApplicationFactory.CreateDbContext(connectionString);
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync("AddAddresses", cancellationToken: Ct);

        // 23:30 UTC is already the next day in Berlin (CEST).
        var id = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO opportunities (id, title, stage_id, is_archived, created_at, updated_at)
            VALUES ({id}, 'Migration', {DefaultStages.New}, false, '2026-09-30T23:30:00Z', '2026-09-30T23:30:00Z')
            """, Ct);

        await migrator.MigrateAsync(cancellationToken: Ct);

        var receivedOn = await db.Database
            .SqlQuery<DateOnly>($"SELECT received_on AS \"Value\" FROM opportunities WHERE id = {id}")
            .SingleAsync(Ct);
        receivedOn.Should().Be(new DateOnly(2026, 10, 1));
        (await db.Opportunities.SingleAsync(Ct)).ReceivedOn.Should().Be(new DateOnly(2026, 10, 1));
    }

    [Fact]
    public async Task AddPropertyDefinitions_ExistingValues_DefinesSystemAndUsedKeys()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"migration_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var db = CrmWebApplicationFactory.CreateDbContext(connectionString);
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync("RenameExtraFieldsToCustomProperties", cancellationToken: Ct);

        var now = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlAsync($$"""
            INSERT INTO contacts (id, last_name, is_archived, custom_properties, created_at, updated_at)
            VALUES ({{Guid.CreateVersion7()}}, 'Lovelace', false, '{"HubSpotRecordId": "101", "industry": "IT"}'::jsonb, {{now}}, {{now}}),
                   ({{Guid.CreateVersion7()}}, 'Hopper', false, '{"Industry": "Navy", "mit leer": "x", "zeta": "z"}'::jsonb, {{now}}, {{now}})
            """, Ct);
        await db.Database.ExecuteSqlAsync($$"""
            INSERT INTO organizations (id, name, type, is_archived, custom_properties, created_at, updated_at)
            VALUES ({{Guid.CreateVersion7()}}, 'Contoso', 'Other', false, '{"VatId": "DE1", "vatid": "DE2", "branche": "IT"}'::jsonb, {{now}}, {{now}})
            """, Ct);

        await migrator.MigrateAsync(cancellationToken: Ct);

        var definitions = await db.PropertyDefinitions
            .OrderBy(d => d.EntityType).ThenBy(d => d.SortOrder)
            .Select(d => new { d.EntityType, d.Key, d.Label, d.Type, d.SortOrder, d.IsSystem })
            .ToListAsync(Ct);
        definitions.Should().Equal(
            new { EntityType = PropertyEntityType.Contact, Key = "HubSpotRecordId", Label = "HubSpot-ID", Type = PropertyType.Text, SortOrder = 0, IsSystem = true },
            new { EntityType = PropertyEntityType.Contact, Key = "Industry", Label = "Industry", Type = PropertyType.Text, SortOrder = 1, IsSystem = false },
            new { EntityType = PropertyEntityType.Contact, Key = "zeta", Label = "zeta", Type = PropertyType.Text, SortOrder = 2, IsSystem = false },
            new { EntityType = PropertyEntityType.Organization, Key = "LegalForm", Label = "Rechtsform", Type = PropertyType.Text, SortOrder = 0, IsSystem = true },
            new { EntityType = PropertyEntityType.Organization, Key = "RegisterCourt", Label = "Registergericht", Type = PropertyType.Text, SortOrder = 1, IsSystem = true },
            new { EntityType = PropertyEntityType.Organization, Key = "RegisterNumber", Label = "Registernummer", Type = PropertyType.Text, SortOrder = 2, IsSystem = true },
            new { EntityType = PropertyEntityType.Organization, Key = "ManagingDirectors", Label = "Geschäftsführung", Type = PropertyType.LongText, SortOrder = 3, IsSystem = true },
            new { EntityType = PropertyEntityType.Organization, Key = "VatId", Label = "USt-IdNr.", Type = PropertyType.Text, SortOrder = 4, IsSystem = true },
            new { EntityType = PropertyEntityType.Organization, Key = "HubSpotRecordId", Label = "HubSpot-ID", Type = PropertyType.Text, SortOrder = 5, IsSystem = true },
            new { EntityType = PropertyEntityType.Organization, Key = "branche", Label = "branche", Type = PropertyType.Text, SortOrder = 6, IsSystem = false });

        var generatedIds = await db.PropertyDefinitions.Where(d => !d.IsSystem).Select(d => d.Id).ToListAsync(Ct);
        generatedIds.Should().OnlyContain(id => id.Version == 7);
        generatedIds.Should().OnlyHaveUniqueItems();
    }
}
