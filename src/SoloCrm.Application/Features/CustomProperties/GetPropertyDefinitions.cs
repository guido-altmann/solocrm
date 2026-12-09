using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>The custom property definitions, of one entity type or all, in their order (SPEC 2.7).</summary>
public static class GetPropertyDefinitions
{
    public sealed record Query(PropertyEntityType? EntityType = null);

    public sealed record Result(IReadOnlyList<PropertyDefinitionItem> Items);

    public sealed class Validator : AbstractValidator<Query>
    {
        public Validator()
        {
            RuleFor(q => q.EntityType).IsInEnum().WithMessage("Unbekannter Datensatztyp.");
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
            var definitions = db.PropertyDefinitions.AsNoTracking();
            if (query.EntityType is { } entityType)
            {
                definitions = definitions.Where(d => d.EntityType == entityType);
            }

            return new Result(await CustomPropertyRules.Items(definitions).ToListAsync(cancellationToken));
        }
    }
}
