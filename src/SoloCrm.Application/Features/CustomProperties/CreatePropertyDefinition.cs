using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>
/// Defines a custom property at the end of its entity type's order (SPEC 2.7). The key is derived from the label, avoids
/// the keys of other definitions and of stored values, and stays fixed, like the type.
/// </summary>
public static class CreatePropertyDefinition
{
    public sealed record Command(PropertyEntityType EntityType, string? Label, PropertyType Type, IReadOnlyList<string>? Options = null);

    public sealed record Result(Guid Id, string Key);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.EntityType).IsInEnum().WithMessage("Unbekannter Datensatztyp.");
            RuleFor(c => c.Label).ValidPropertyLabel();
            RuleFor(c => c.Type).IsInEnum().WithMessage("Unbekannter Feldtyp.");
            RuleFor(c => c.Options).ValidOptions().When(c => c.Type == PropertyType.Select);
            RuleFor(c => c.Options)
                .Must(options => options is null || options.Count == 0)
                .WithMessage("Nur Auswahllisten haben Optionen.")
                .When(c => c.Type != PropertyType.Select);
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
            var existing = await db.PropertyDefinitions
                .Where(d => d.EntityType == command.EntityType)
                .Select(d => new { d.Key, d.SortOrder })
                .ToListAsync(cancellationToken);
            if (existing.Count >= PropertyDefinition.MaxPerEntityType)
            {
                return CustomPropertyErrors.LimitReached;
            }

            var label = PropertyDefinition.NormalizeLabel(command.Label!);
            if (await CustomPropertyRules.IsLabelTakenAsync(db, command.EntityType, label, null, cancellationToken))
            {
                return CustomPropertyErrors.DuplicateLabel;
            }

            // Values stored without a definition (left by the migration, SPEC 2.7) must not resurface under the new key.
            var storedKeys = await db.StoredCustomPropertyKeys(command.EntityType).ToListAsync(cancellationToken);
            var definition = PropertyDefinition.Create(
                command.EntityType,
                PropertyKey.FromLabel(label, [.. existing.Select(e => e.Key), .. storedKeys]),
                label,
                command.Type,
                command.Type == PropertyType.Select ? command.Options : null,
                existing.Count == 0 ? 0 : existing.Max(e => e.SortOrder) + 1);
            db.PropertyDefinitions.Add(definition);
            await db.SaveChangesAsync(cancellationToken);

            return new Result(definition.Id, definition.Key);
        }
    }
}
