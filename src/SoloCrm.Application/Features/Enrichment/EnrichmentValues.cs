using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.Common;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Domain.Enrichment;
using SoloCrm.Domain.Organizations;

namespace SoloCrm.Application.Features.Enrichment;

/// <summary>Readable German texts and the live value of suggestion fields (shared by the suggestion list and the timeline).</summary>
public static class EnrichmentValues
{
    public static string Label(EnrichmentField field) => field switch
    {
        EnrichmentField.Address => "Adresse",
        EnrichmentField.Phone => "Telefon",
        EnrichmentField.Email => "E-Mail",
        EnrichmentField.LegalForm => "Rechtsform",
        EnrichmentField.RegisterCourt => "Registergericht",
        EnrichmentField.RegisterNumber => "Registernummer",
        EnrichmentField.ManagingDirectors => "Geschäftsführung",
        EnrichmentField.VatId => "USt-IdNr.",
        EnrichmentField.CompanyProfile => "Firmenprofil",
        EnrichmentField.Name => "Name",
        _ => field.ToString(),
    };

    /// <summary>
    /// The labels of all fields; the imprint details carry the label of their system custom property, which the user
    /// may have renamed (SPEC 2.7). Falls back to <see cref="Label(EnrichmentField)"/>.
    /// </summary>
    public static async Task<IReadOnlyDictionary<EnrichmentField, string>> LabelsAsync(ICrmDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var keys = Enum.GetValues<EnrichmentField>()
            .Select(EnrichmentFieldKeys.SystemProperty)
            .OfType<SystemProperty>()
            .Select(p => p.Key)
            .ToList();
        var labels = await db.PropertyDefinitions
            .AsNoTracking()
            .Where(d => d.EntityType == PropertyEntityType.Organization && d.IsSystem && keys.Contains(d.Key))
            .ToDictionaryAsync(d => d.Key, d => d.Label, StringComparer.Ordinal, cancellationToken);

        return Enum.GetValues<EnrichmentField>().ToDictionary(
            field => field,
            field => EnrichmentFieldKeys.SystemProperty(field) is { } property && labels.TryGetValue(property.Key, out var label)
                ? label
                : Label(field));
    }

    /// <summary>
    /// The value as one readable line: the address JSON as „Straße, PLZ Ort, Land“, everything else unchanged.
    /// </summary>
    public static string Display(EnrichmentField field, string value)
    {
        if (field != EnrichmentField.Address)
        {
            return value;
        }

        return EnrichmentAddress.TryParse(value) is { } address ? Display(address.ToAddress()) : value;
    }

    /// <summary>The value of the organization today, as stored in a suggestion; <c>null</c> if the field is empty.</summary>
    public static string? LiveValue(Organization organization, EnrichmentField field)
    {
        ArgumentNullException.ThrowIfNull(organization);

        return field switch
        {
            EnrichmentField.Name => organization.Name,
            EnrichmentField.Address => EnrichmentAddress.FromAddress(organization.Address)?.ToJson(),
            EnrichmentField.Phone => organization.Phone,
            EnrichmentField.Email => organization.Email,
            EnrichmentField.CompanyProfile => null,
            _ => EnrichmentFieldKeys.SystemProperty(field) is { } property
                && organization.CustomProperties.TryGetValue(property.Key, out var value)
                    ? value.ToInvariantString()
                    : null,
        };
    }

    /// <summary>The distinct host names of the sources without <c>www.</c>, e.g. „example.com, handelsregister.de“.</summary>
    public static string SourceHosts(IEnumerable<string> sourceUrls)
    {
        ArgumentNullException.ThrowIfNull(sourceUrls);

        var hosts = sourceUrls
            .Select(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) ? uri.Host : null)
            .Where(h => !string.IsNullOrEmpty(h))
            .Select(h => h!.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? h[4..] : h)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", hosts);
    }

    private static string Display(Address address)
    {
        var city = string.Join(' ', new[] { address.PostalCode, address.City }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.Join(
            ", ",
            new[] { address.Street, address.Street2, city, address.Region, address.CountryCode }
                .Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}
