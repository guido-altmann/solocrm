using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>
/// All custom properties of a record's entity type in their order, with the record's value or <c>null</c>
/// (SPEC 2.7, section „Weitere Felder“ of the detail view). Values without definition are left out.
/// </summary>
public static class GetCustomProperties
{
    public sealed record Query(PropertyEntityType EntityType, Guid RecordId);

    public sealed record Item(PropertyDefinitionItem Definition, PropertyValue? Value);

    public sealed record Result(IReadOnlyList<Item> Items);

    public sealed class Validator : AbstractValidator<Query>
    {
        public Validator()
        {
            RuleFor(q => q.EntityType).IsInEnum().WithMessage("Unbekannter Datensatztyp.");
            RuleFor(q => q.RecordId).NotEmpty();
        }
    }

    public sealed class Handler(ICrmDbContextFactory dbFactory, IValidator<Query> validator) : IQueryHandler<Query, Result>
    {
        public async Task<Result<Result>> Handle(Query query, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(query, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var values = query.EntityType switch
            {
                PropertyEntityType.Contact => await db.Contacts.Where(c => c.Id == query.RecordId)
                    .Select(c => c.CustomProperties).SingleOrDefaultAsync(cancellationToken),
                PropertyEntityType.Organization => await db.Organizations.Where(o => o.Id == query.RecordId)
                    .Select(o => o.CustomProperties).SingleOrDefaultAsync(cancellationToken),
                _ => await db.Opportunities.Where(o => o.Id == query.RecordId)
                    .Select(o => o.CustomProperties).SingleOrDefaultAsync(cancellationToken),
            };
            if (values is null)
            {
                return CustomPropertyErrors.RecordNotFound;
            }

            var definitions = await CustomPropertyRules
                .Items(db.PropertyDefinitions.AsNoTracking().Where(d => d.EntityType == query.EntityType))
                .ToListAsync(cancellationToken);

            return new Result(definitions
                .Select(d => new Item(d, values.TryGetValue(d.Key, out var value) ? value : null))
                .ToList());
        }
    }
}
