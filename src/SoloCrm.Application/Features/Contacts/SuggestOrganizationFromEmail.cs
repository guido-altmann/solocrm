using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.Organizations;

namespace SoloCrm.Application.Features.Contacts;

/// <summary>
/// The hint in the contact dialog (SOL-47): which organization <see cref="CreateContact"/> would assign or create for
/// the domain of an e-mail address. Free-mail and malformed addresses give no suggestion.
/// </summary>
public static class SuggestOrganizationFromEmail
{
    public sealed record Query(string? Email);

    /// <param name="Suggestion"><c>null</c> if the address has no company domain.</param>
    public sealed record Result(Suggestion? Suggestion);

    /// <param name="Domain">The e-mail domain for an existing organization; for a new one the registrable domain that
    /// becomes its website.</param>
    /// <param name="ExistingId">The organization that would be assigned; <c>null</c> if <paramref name="Name"/> would be created.</param>
    public sealed record Suggestion(string Domain, string Name, Guid? ExistingId, bool IsArchived);

    public sealed class Handler(ICrmDbContextFactory dbFactory) : IQueryHandler<Query, Result>
    {
        public async Task<Result<Result>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (!EmailDomain.TryGetCompanyDomain(query.Email, out var domain))
            {
                return new Result(null);
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var existing = await ContactRules.FindOrganizationByEmailDomainAsync(db, domain, cancellationToken);
            return new Result(existing is null
                ? new Suggestion(EmailDomain.RegistrableDomain(domain), EmailDomain.DeriveOrganizationName(domain), null, false)
                : new Suggestion(domain, existing.Name, existing.Id, existing.IsArchived));
        }
    }
}
