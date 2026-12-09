using SoloCrm.Domain.CustomProperties;
using SoloCrm.Domain.Enrichment;

namespace SoloCrm.Application.Features.Enrichment;

/// <summary>The system custom properties that hold the imprint details (SPEC 9.3, 2.7).</summary>
public static class EnrichmentFieldKeys
{
    /// <returns>The property, or <c>null</c> for fields that have their own place (name, address, phone, e-mail, company profile).</returns>
    public static SystemProperty? SystemProperty(EnrichmentField field) => field switch
    {
        EnrichmentField.LegalForm => SystemProperties.LegalForm,
        EnrichmentField.RegisterCourt => SystemProperties.RegisterCourt,
        EnrichmentField.RegisterNumber => SystemProperties.RegisterNumber,
        EnrichmentField.ManagingDirectors => SystemProperties.ManagingDirectors,
        EnrichmentField.VatId => SystemProperties.VatId,
        _ => null,
    };
}
