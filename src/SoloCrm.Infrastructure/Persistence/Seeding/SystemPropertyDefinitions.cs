using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Infrastructure.Persistence.Seeding;

/// <summary>
/// The definitions of the <see cref="SystemProperties"/> (SPEC 2.7), seeded by migration with fixed ids. The sort order
/// counts per entity type in the order of <see cref="SystemProperties.All"/>.
/// </summary>
public static class SystemPropertyDefinitions
{
    internal static readonly DateTimeOffset SeededAt = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Fixed id of a system property's definition.</summary>
    public static Guid IdOf(SystemProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var index = SystemProperties.All.ToList().IndexOf(property);
        return index < 0
            ? throw new ArgumentException($"'{property.Key}' is not a system property.", nameof(property))
            : new Guid($"0199a000-0000-7000-8001-{index + 1:D12}");
    }

    internal static IEnumerable<object> SeedData =>
        SystemProperties.All
            .GroupBy(p => p.EntityType)
            .SelectMany(group => group.Select((property, sortOrder) => (object)new
            {
                Id = IdOf(property),
                property.EntityType,
                property.Key,
                property.Label,
                property.Type,
                Options = Array.Empty<string>(),
                SortOrder = sortOrder,
                IsSystem = true,
                CreatedAt = SeededAt,
                UpdatedAt = SeededAt,
            }));
}
