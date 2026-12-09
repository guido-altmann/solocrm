using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>
/// How many records (archived included) have a value for a custom property, and per option of a select property: the
/// numbers for the delete confirmation and for removing options (SPEC 2.7).
/// </summary>
public static class GetPropertyDefinitionUsage
{
    public sealed record Query(Guid Id);

    public sealed record OptionUsage(string Option, int Count);

    public sealed record Result(Guid Id, int RecordCount, IReadOnlyList<OptionUsage> Options);

    public sealed class Validator : AbstractValidator<Query>
    {
        public Validator()
        {
            RuleFor(q => q.Id).NotEmpty();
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
            var definition = await db.PropertyDefinitions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == query.Id, cancellationToken);
            if (definition is null)
            {
                return CustomPropertyErrors.NotFound;
            }

            var recordCount = await CustomPropertyRules.CountRecordsAsync(
                db, definition.EntityType, CustomPropertyCondition.HasValue(definition.Key), cancellationToken);

            var options = new List<OptionUsage>(definition.Options.Count);
            foreach (var option in definition.Options)
            {
                var condition = new CustomPropertyCondition(definition.Key, CustomPropertyMatch.Equals, PropertyValue.Of(option));
                options.Add(new OptionUsage(
                    option, await CustomPropertyRules.CountRecordsAsync(db, definition.EntityType, condition, cancellationToken)));
            }

            return new Result(definition.Id, recordCount, options);
        }
    }
}
