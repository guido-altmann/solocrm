namespace SoloCrm.Domain.Enrichment;

/// <summary>
/// What a suggestion proposes (SPEC 9.3). The address is one suggestion as a whole; legal form, register court and
/// number, managing directors and VAT id end up in system custom properties (SPEC 2.7); the company profile becomes a note. The name is
/// the official company name, mainly for organizations created from an e-mail domain (SOL-47).
/// </summary>
public enum EnrichmentField
{
    Address,
    Phone,
    Email,
    LegalForm,
    RegisterCourt,
    RegisterNumber,
    ManagingDirectors,
    VatId,
    CompanyProfile,
    Name,
}
