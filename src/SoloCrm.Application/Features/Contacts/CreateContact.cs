using FluentValidation;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Common;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Application.Features.Enrichment;
using SoloCrm.Domain.Common;
using SoloCrm.Domain.Contacts;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Domain.Enrichment;
using SoloCrm.Domain.Organizations;

namespace SoloCrm.Application.Features.Contacts;

/// <summary>
/// Creates a contact; only a first or last name is required (US-01). Optionally assigns an existing
/// or a newly created organization (US-02), or, on request, the organization of the e-mail domain (SOL-47).
/// </summary>
public static class CreateContact
{
    /// <param name="OrganizationFromEmailDomain">
    /// Only when neither <paramref name="OrganizationId"/> nor <paramref name="NewOrganizationName"/> is given and the
    /// e-mail has a company domain: assigns the organization with this website, or creates one and queues its
    /// enrichment (SOL-47).
    /// </param>
    public sealed record Command(
        string? FirstName,
        string? LastName,
        string? Email = null,
        string? Phone = null,
        string? JobTitle = null,
        string? LinkedInUrl = null,
        Guid? OrganizationId = null,
        string? NewOrganizationName = null,
        LeadSource? Source = null,
        AddressData? Address = null,
        bool OrganizationFromEmailDomain = false,
        IReadOnlyDictionary<string, PropertyValue?>? CustomProperties = null) : IContactFields;

    /// <param name="DomainOrganization">What happened with the organization of the e-mail domain; <c>null</c> if nothing.</param>
    public sealed record Result(Guid Id, DomainOrganization? DomainOrganization = null);

    /// <summary>The organization of the e-mail domain and whether it was enriched.</summary>
    /// <param name="IsArchived">Only an existing organization can be archived: one is assigned when no active one matches.</param>
    public sealed record DomainOrganization(Guid Id, string Name, bool Created, DomainEnrichment Enrichment, bool IsArchived = false);

    public enum DomainEnrichment
    {
        /// <summary>An existing organization was assigned; it is not enriched again automatically.</summary>
        NotRequested,

        Requested,

        /// <summary>The organization was created, but the agent is not configured (<c>Ai__*</c>).</summary>
        NotConfigured,

        /// <summary>The organization was created, but the daily cap is reached.</summary>
        DailyLimitReached,
    }

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            Include(new ContactFieldsValidator<Command>());
        }
    }

    public sealed class Handler(
        ICrmDbContextFactory dbFactory,
        IValidator<Command> validator,
        IEnrichmentAvailability enrichmentAvailability,
        IEnrichmentProvider enrichmentProvider,
        EnrichmentOptions enrichmentOptions,
        AppClock clock) : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

            var customProperties = await CustomPropertyRules.NormalizeAsync(
                db, PropertyEntityType.Contact, command.CustomProperties, CustomPropertyRules.ErrorPrefix, cancellationToken);
            if (customProperties.IsFailure)
            {
                return customProperties.Error;
            }

            if (await ContactRules.IsEmailTakenAsync(db, command.Email, null, cancellationToken))
            {
                return ContactErrors.DuplicateEmail;
            }

            var organization = await ContactRules.ResolveOrganizationAsync(db, command, cancellationToken);
            if (organization.IsFailure)
            {
                return organization.Error;
            }

            var domainOrganization = organization.Value is null && command.OrganizationFromEmailDomain
                ? await ResolveDomainOrganizationAsync(db, command.Email, cancellationToken)
                : null;

            var contact = Contact.Create(
                command.FirstName,
                command.LastName,
                command.Email,
                command.Phone,
                command.JobTitle,
                command.LinkedInUrl,
                organization.Value ?? domainOrganization?.Id,
                command.Source,
                command.Address?.ToAddress());

            db.Contacts.Add(contact);
            CustomPropertyRules.Apply(contact, customProperties.Value);
            await db.SaveChangesAsync(cancellationToken);

            return new Result(contact.Id, domainOrganization);
        }

        /// <summary>
        /// Assigns the organization of the e-mail domain, or adds a new one with the registrable domain as website and its enrichment
        /// request to <paramref name="db"/>, so both are saved together with the contact.
        /// </summary>
        private async Task<DomainOrganization?> ResolveDomainOrganizationAsync(
            ICrmDbContext db,
            string? email,
            CancellationToken cancellationToken)
        {
            if (!EmailDomain.TryGetCompanyDomain(email, out var domain))
            {
                return null;
            }

            if (await ContactRules.FindOrganizationByEmailDomainAsync(db, domain, cancellationToken) is { } existing)
            {
                return new DomainOrganization(existing.Id, existing.Name, Created: false, DomainEnrichment.NotRequested, existing.IsArchived);
            }

            var organization = Organization.Create(
                EmailDomain.DeriveOrganizationName(domain),
                OrganizationType.Other,
                EmailDomain.WebsiteOf(domain));
            db.Organizations.Add(organization);

            DomainEnrichment enrichment;
            if (!enrichmentAvailability.IsAvailable)
            {
                enrichment = DomainEnrichment.NotConfigured;
            }
            else if (await EnrichmentQuota.IsDailyLimitReachedAsync(db, enrichmentOptions, clock, cancellationToken))
            {
                enrichment = DomainEnrichment.DailyLimitReached;
            }
            else
            {
                db.EnrichmentRequests.Add(EnrichmentRequest.Create(
                    EnrichmentTargetType.Organization, organization.Id, enrichmentProvider.Name, clock.UtcNow));
                enrichment = DomainEnrichment.Requested;
            }

            return new DomainOrganization(organization.Id, organization.Name, Created: true, enrichment);
        }
    }
}
