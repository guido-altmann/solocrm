using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>
/// Deletes a custom property and its values on all records, archived included (SPEC 2.7). The values are removed
/// through the entities, so every record gets its audit entry. System properties cannot be deleted.
/// </summary>
public static class DeletePropertyDefinition
{
    public sealed record Command(Guid Id);

    public sealed record Result(Guid Id, int RemovedValues);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Id).NotEmpty();
        }
    }

    public sealed class Handler(ICrmDbContextFactory dbFactory, IValidator<Command> validator) : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var definition = await db.PropertyDefinitions.SingleOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
            if (definition is null)
            {
                return CustomPropertyErrors.NotFound;
            }

            if (definition.IsSystem)
            {
                return CustomPropertyErrors.SystemProperty;
            }

            var ids = db.RecordIdsWithCustomProperty(definition.EntityType, CustomPropertyCondition.HasValue(definition.Key));
            var records = await CustomPropertyRules.LoadRecordsAsync(db, definition.EntityType, ids, cancellationToken);
            foreach (var record in records)
            {
                record.SetCustomProperty(definition, null);
            }

            db.PropertyDefinitions.Remove(definition);
            await db.SaveChangesAsync(cancellationToken);

            return new Result(definition.Id, records.Count);
        }
    }
}
