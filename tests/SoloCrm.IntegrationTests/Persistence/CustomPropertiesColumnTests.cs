using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SoloCrm.Domain.Auditing;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.IntegrationTests.Persistence;

/// <summary>The jsonb mapping of custom properties (ADR-018).</summary>
[Trait("Category", "Integration")]
public sealed class CustomPropertiesColumnTests : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly ProbeDatabase _database;

    public CustomPropertiesColumnTests(PostgresFixture postgres)
    {
        _database = new ProbeDatabase(postgres, new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero)));
    }

    public async ValueTask InitializeAsync() => await _database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task SaveChanges_EachValueShape_RoundTripsAsTypedJson()
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new Probe("probe");
        probe.SetCustomProperty("branche", PropertyValue.Of("IT"));
        probe.SetCustomProperty("budget", PropertyValue.Of(12_000.5m));
        probe.SetCustomProperty("start", PropertyValue.Of(new DateOnly(2026, 12, 9)));
        probe.SetCustomProperty("aktiv", PropertyValue.True);
        await using (var db = _database.CreateContext())
        {
            db.Probes.Add(probe);
            await db.SaveChangesAsync(ct);
        }

        await using var verify = _database.CreateContext();
        var loaded = await verify.Probes.SingleAsync(p => p.Id == probe.Id, ct);
        loaded.CustomProperties.Should().Equal(probe.CustomProperties);
        var json = await verify.Database
            .SqlQuery<string>($"SELECT custom_properties::text AS \"Value\" FROM probes WHERE id = {probe.Id}")
            .SingleAsync(ct);
        json.Should().Be("""{"aktiv": true, "start": "2026-12-09", "budget": 12000.5, "branche": "IT"}""");
    }

    [Fact]
    public async Task Load_ForeignJsonValues_IgnoresThem()
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new Probe("foreign");
        await using (var db = _database.CreateContext())
        {
            db.Probes.Add(probe);
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlAsync(
                $$"""UPDATE probes SET custom_properties = '{"a": false, "b": null, "c": {"x": 1}, "d": [1], "e": "ok"}'::jsonb WHERE id = {{probe.Id}}""",
                ct);
        }

        await using var verify = _database.CreateContext();
        var loaded = await verify.Probes.SingleAsync(p => p.Id == probe.Id, ct);

        loaded.CustomProperties.Should().Equal(new Dictionary<string, PropertyValue> { ["e"] = PropertyValue.Of("ok") });
    }

    [Fact]
    public async Task SaveChanges_ChangedNumber_AuditsSortedJson()
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new Probe("audited");
        probe.SetCustomProperty("z", PropertyValue.Of("last"));
        await using (var db = _database.CreateContext())
        {
            db.Probes.Add(probe);
            await db.SaveChangesAsync(ct);
        }

        await using (var db = _database.CreateContext())
        {
            var loaded = await db.Probes.SingleAsync(p => p.Id == probe.Id, ct);
            loaded.SetCustomProperty("a", PropertyValue.Of(1.25m));
            await db.SaveChangesAsync(ct);
        }

        await using var verify = _database.CreateContext();
        var entry = await verify.AuditEntries.SingleAsync(e => e.EntityId == probe.Id && e.Action == AuditAction.Updated, ct);
        entry.Changes.Should().Equal(new AuditChange("CustomProperties", """{"z":"last"}""", """{"a":1.25,"z":"last"}"""));
    }

    [Fact]
    public async Task SaveChanges_SelectDefinition_RoundTripsOptionsAndAudits()
    {
        var ct = TestContext.Current.CancellationToken;
        var definition = PropertyDefinition.Create(
            PropertyEntityType.Organization, "kundenstatus", "Kundenstatus", PropertyType.Select, ["Aktiv", "Ruhend"], 10);
        await using (var db = _database.CreateContext())
        {
            db.PropertyDefinitions.Add(definition);
            await db.SaveChangesAsync(ct);
        }

        await using var verify = _database.CreateContext();
        var loaded = await verify.PropertyDefinitions.SingleAsync(d => d.Id == definition.Id, ct);
        loaded.Options.Should().Equal("Aktiv", "Ruhend");
        loaded.Format.Should().Be(definition.Format);
        (await verify.AuditEntries.AnyAsync(e => e.EntityId == definition.Id && e.Action == AuditAction.Created, ct))
            .Should().BeTrue();
    }

    [Fact]
    public async Task SaveChanges_LabelOfSystemPropertyForOtherEntityType_IsAllowed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = _database.CreateContext();
        db.PropertyDefinitions.Add(
            PropertyDefinition.Create(PropertyEntityType.Contact, "rechtsform", "rechtsform", PropertyType.Text, null, 10));

        var act = () => db.SaveChangesAsync(ct);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task SaveChanges_LabelTakenRegardlessOfCase_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = _database.CreateContext();
        db.PropertyDefinitions.Add(
            PropertyDefinition.Create(PropertyEntityType.Organization, "rechtsform2", "RECHTSFORM", PropertyType.Text, null, 10));

        var act = () => db.SaveChangesAsync(ct);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task EnsureCreated_SystemProperties_AreSeeded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = _database.CreateContext();

        var keys = await db.PropertyDefinitions.Where(d => d.IsSystem).Select(d => d.Key).ToListAsync(ct);

        keys.Should().BeEquivalentTo(SystemProperties.All.Select(p => p.Key));
    }
}
