using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using SoloCrm.Domain.Common;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Infrastructure.Persistence;
using SoloCrm.Infrastructure.Persistence.Interceptors;

namespace SoloCrm.IntegrationTests.Persistence;

/// <summary>
/// Own database per test class instance with the CRM model plus a probe entity, wired with all interceptors.
/// </summary>
public sealed class ProbeDatabase(PostgresFixture postgres, FakeTimeProvider time)
{
    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
    {
        Database = $"probe_{Guid.NewGuid():N}",
    }.ConnectionString;

    public async Task EnsureCreatedAsync(CancellationToken ct)
    {
        await using var db = CreateContext();
        await db.Database.EnsureCreatedAsync(ct);
    }

    public ProbeDbContext CreateContext() => new(new DbContextOptionsBuilder<ProbeDbContext>()
        .UseNpgsql(_connectionString)
        .UseSnakeCaseNamingConvention()
        .AddInterceptors(new TimestampInterceptor(time), new AuditInterceptor(time), new OutboxInterceptor(time))
        .Options);
}

public sealed class ProbeDbContext(DbContextOptions options) : CrmDbContext(options)
{
    public DbSet<Probe> Probes => Set<Probe>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<Probe>().HasIndex(p => p.Name).IsUnique();
    }
}

public sealed class Probe : ArchivableEntity, IAuditable, IHasCustomProperties
{
    public Probe(string name, int? size = null)
    {
        Name = name;
        Size = size;
    }

    public string Name { get; private set; }

    public int? Size { get; private set; }

    public IReadOnlyDictionary<string, PropertyValue> CustomProperties { get; private set; } = CustomPropertyValues.Empty;

    public void Change(string name, int? size)
    {
        Name = name;
        Size = size;
    }

    public void SetCustomProperty(string key, PropertyValue value) =>
        CustomProperties = new Dictionary<string, PropertyValue>(CustomProperties) { [key] = value };

    public void SetCustomProperty(ICustomProperty property, PropertyValue? value) =>
        throw new NotSupportedException("Probes have no property definitions; use the key overload.");

    public void Raise(IDomainEvent domainEvent) => AddDomainEvent(domainEvent);
}

public sealed record ProbeRenamed(Guid ProbeId, string Name) : IDomainEvent;
