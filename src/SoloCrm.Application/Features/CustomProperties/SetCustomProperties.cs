using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>
/// Sets or clears (<c>null</c>) custom property values of one record, all or none (SPEC 2.7). Each value is checked
/// against its property; errors are reported under the property's key. Archived records can be edited like in the
/// detail view.
/// </summary>
public static class SetCustomProperties
{
    public sealed record Command(PropertyEntityType EntityType, Guid RecordId, IReadOnlyDictionary<string, PropertyValue?> Values);

    public sealed record Result(Guid RecordId, IReadOnlyDictionary<string, PropertyValue> Values);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.EntityType).IsInEnum().WithMessage("Unbekannter Datensatztyp.");
            RuleFor(c => c.RecordId).NotEmpty();
            RuleFor(c => c.Values).NotNull();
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
            var keys = command.Values.Keys.ToList();
            var definitions = await db.PropertyDefinitions
                .AsNoTracking()
                .Where(d => d.EntityType == command.EntityType && keys.Contains(d.Key))
                .ToDictionaryAsync(d => d.Key, StringComparer.Ordinal, cancellationToken);

            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var normalized = new List<(PropertyDefinition Definition, PropertyValue? Value)>(keys.Count);
            foreach (var (key, value) in command.Values)
            {
                if (!definitions.TryGetValue(key, out var definition))
                {
                    errors[key] = ["Unbekanntes Feld."];
                }
                else if (value is null)
                {
                    normalized.Add((definition, null));
                }
                else if (definition.Format.TryNormalize(value, out var accepted, out var error))
                {
                    normalized.Add((definition, accepted));
                }
                else
                {
                    errors[key] = [CustomPropertyRules.Message(error)];
                }
            }

            if (errors.Count > 0)
            {
                return new ValidationError(errors);
            }

            var record = await CustomPropertyRules.FindRecordAsync(db, command.EntityType, command.RecordId, cancellationToken);
            if (record is null)
            {
                return CustomPropertyErrors.RecordNotFound;
            }

            foreach (var (definition, value) in normalized)
            {
                record.SetCustomProperty(definition, value);
            }

            await db.SaveChangesAsync(cancellationToken);

            return new Result(command.RecordId, record.CustomProperties);
        }
    }
}
