namespace SoloCrm.Domain.CustomProperties;

/// <summary>A custom property that code writes; key and type are fixed (SPEC 2.7).</summary>
public sealed record SystemProperty(PropertyEntityType EntityType, string Key, string Label, PropertyType Type)
    : ICustomProperty
{
    public PropertyFormat Format { get; } = PropertyFormat.Create(Type);
}

/// <summary>
/// The system properties (SPEC 2.7): imprint details from the enrichment (SPEC 9.3) and the HubSpot record id that the
/// CSV import uses to recognize records (US-16). Labels here are the initial ones; the user may rename them.
/// </summary>
public static class SystemProperties
{
    public const string HubSpotRecordIdKey = "HubSpotRecordId";

    public static SystemProperty LegalForm { get; } =
        new(PropertyEntityType.Organization, "LegalForm", "Rechtsform", PropertyType.Text);

    public static SystemProperty RegisterCourt { get; } =
        new(PropertyEntityType.Organization, "RegisterCourt", "Registergericht", PropertyType.Text);

    public static SystemProperty RegisterNumber { get; } =
        new(PropertyEntityType.Organization, "RegisterNumber", "Registernummer", PropertyType.Text);

    public static SystemProperty ManagingDirectors { get; } =
        new(PropertyEntityType.Organization, "ManagingDirectors", "Geschäftsführung", PropertyType.LongText);

    public static SystemProperty VatId { get; } =
        new(PropertyEntityType.Organization, "VatId", "USt-IdNr.", PropertyType.Text);

    public static SystemProperty ContactHubSpotRecordId { get; } =
        new(PropertyEntityType.Contact, HubSpotRecordIdKey, "HubSpot-ID", PropertyType.Text);

    public static SystemProperty OrganizationHubSpotRecordId { get; } =
        new(PropertyEntityType.Organization, HubSpotRecordIdKey, "HubSpot-ID", PropertyType.Text);

    /// <summary>All system properties in their initial order per entity type.</summary>
    public static IReadOnlyList<SystemProperty> All { get; } =
    [
        ContactHubSpotRecordId,
        LegalForm,
        RegisterCourt,
        RegisterNumber,
        ManagingDirectors,
        VatId,
        OrganizationHubSpotRecordId,
    ];
}
