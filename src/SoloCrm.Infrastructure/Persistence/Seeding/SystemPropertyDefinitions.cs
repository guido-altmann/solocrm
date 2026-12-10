using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Infrastructure.Persistence.Seeding;

/// <summary>
/// The definitions of the <see cref="SystemProperties"/> (SPEC 2.7), seeded by migration. Id and initial sort order are
/// written out per property, not derived from list positions: changing them would rewrite rows that already exist.
/// A new system property gets the next free number.
/// </summary>
public static class SystemPropertyDefinitions
{
    internal static readonly DateTimeOffset SeededAt = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<(SystemProperty Property, int Number, int SortOrder)> Seeds =
    [
        (SystemProperties.ContactHubSpotRecordId, 1, 0),
        (SystemProperties.LegalForm, 2, 0),
        (SystemProperties.RegisterCourt, 3, 1),
        (SystemProperties.RegisterNumber, 4, 2),
        (SystemProperties.ManagingDirectors, 5, 3),
        (SystemProperties.VatId, 6, 4),
        (SystemProperties.OrganizationHubSpotRecordId, 7, 5),
    ];

    /// <summary>Fixed id of a system property's definition.</summary>
    public static Guid IdOf(SystemProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var seed = Seeds.FirstOrDefault(s => s.Property == property);
        return seed.Property is null
            ? throw new ArgumentException($"'{property.Key}' is not a system property.", nameof(property))
            : Id(seed.Number);
    }

    private static Guid Id(int number) => new($"0199a000-0000-7000-8001-{number:D12}");

    internal static IEnumerable<object> SeedData =>
        Seeds.Select(seed => (object)new
        {
            Id = Id(seed.Number),
            seed.Property.EntityType,
            seed.Property.Key,
            seed.Property.Label,
            seed.Property.Type,
            Options = Array.Empty<string>(),
            seed.SortOrder,
            IsSystem = true,
            CreatedAt = SeededAt,
            UpdatedAt = SeededAt,
        });
}
