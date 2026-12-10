using SoloCrm.Domain.Common;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Domain.Organizations;

/// <summary>
/// A company: end client, agency, partner or other (SPEC 2.3).
/// </summary>
public sealed class Organization : ArchivableEntity, IAuditable, IHasCustomProperties
{
    public const int NameMaxLength = 200;
    public const int WebsiteMaxLength = 500;
    public const int NotesMaxLength = 100_000;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 320;

    // Required by EF Core.
    private Organization()
    {
        Name = null!;
    }

    private Organization(string name)
    {
        Name = name;
    }

    public string Name { get; private set; }

    public OrganizationType Type { get; private set; } = OrganizationType.Other;

    /// <summary>Normalized, see <see cref="Website.TryNormalize"/>.</summary>
    public string? Website { get; private set; }

    /// <summary>Main phone number (SOL-49).</summary>
    public string? Phone { get; private set; }

    /// <summary>General e-mail address (SOL-49); unlike <see cref="Contacts.Contact.Email"/> not unique.</summary>
    public string? Email { get; private set; }

    /// <summary>Postal address (iteration 5 decision 14); <see cref="Address.City"/> replaces the former <c>City</c>.</summary>
    public Address Address { get; private set; } = Address.Empty;

    /// <summary>Free-text master note; the history lives in activities.</summary>
    public string? Notes { get; private set; }

    public IReadOnlyDictionary<string, PropertyValue> CustomProperties { get; private set; } = CustomPropertyValues.Empty;

    public static Organization Create(
        string name,
        OrganizationType type = OrganizationType.Other,
        string? website = null,
        Address? address = null,
        string? notes = null,
        string? phone = null,
        string? email = null)
    {
        var organization = new Organization(RequireName(name));
        organization.Apply(type, website, address, notes, phone, email);
        organization.AddDomainEvent(new OrganizationCreated(organization.Id));
        return organization;
    }

    public void Update(
        string name,
        OrganizationType type,
        string? website,
        Address? address,
        string? notes,
        string? phone,
        string? email)
    {
        Name = RequireName(name);
        Apply(type, website, address, notes, phone, email);
    }

    /// <summary>
    /// Sets or removes (<c>null</c> or blank) the value of a custom property (SPEC 2.7). A new dictionary is assigned,
    /// so the change tracker sees the jsonb value as modified.
    /// </summary>
    /// <exception cref="ArgumentException">The property does not belong to an organization or the value does not fit it.</exception>
    public void SetCustomProperty(ICustomProperty property, PropertyValue? value) =>
        CustomProperties = CustomPropertyValues.With(CustomProperties, PropertyEntityType.Organization, property, value);

    private void Apply(OrganizationType type, string? website, Address? address, string? notes, string? phone, string? email)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown organization type.");
        }

        Type = type;
        Website = NormalizeWebsite(website);
        Address = address ?? Address.Empty;
        Notes = Normalize(notes);
        Phone = Normalize(phone);
        Email = Normalize(email);
    }

    private static string RequireName(string name) =>
        Normalize(name) ?? throw new ArgumentException("An organization requires a name.", nameof(name));

    private static string? NormalizeWebsite(string? website)
    {
        if (string.IsNullOrWhiteSpace(website))
        {
            return null;
        }

        return Organizations.Website.TryNormalize(website, out var normalized)
            ? normalized
            : throw new ArgumentException("The website is not a valid http(s) URL.", nameof(website));
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
