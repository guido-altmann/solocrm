using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>
/// Renames a custom property and, for select properties, replaces its options (SPEC 2.7). Each option names the option
/// it was (<see cref="OptionChange.Original"/>, <c>null</c> for a new one); renamed options rewrite the values of the
/// records through the entities, so they are audited. An option left out is removed, which fails while records use it.
/// </summary>
public static class UpdatePropertyDefinition
{
    public sealed record OptionChange(string? Original, string Name);

    public sealed record Command(Guid Id, string? Label, IReadOnlyList<OptionChange>? Options = null);

    public sealed record Result(Guid Id, string Label, IReadOnlyList<string> Options, int RewrittenRecords);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Id).NotEmpty();
            RuleFor(c => c.Label).ValidPropertyLabel();
            RuleFor(c => c.Options == null ? null : (IReadOnlyList<string>)c.Options.Select(o => o.Name).ToList())
                .ValidOptions()
                .OverridePropertyName(nameof(Command.Options))
                .When(c => c.Options is not null);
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

            var label = PropertyDefinition.NormalizeLabel(command.Label!);
            if (await CustomPropertyRules.IsLabelTakenAsync(db, definition.EntityType, label, definition.Id, cancellationToken))
            {
                return CustomPropertyErrors.DuplicateLabel;
            }

            var renames = new Dictionary<string, string>(StringComparer.Ordinal);
            if (command.Options is { } options)
            {
                if (definition.Type != PropertyType.Select)
                {
                    return OptionsError("Nur Auswahllisten haben Optionen.");
                }

                var originals = options.Where(o => o.Original is not null).Select(o => o.Original!).ToList();
                if (originals.Distinct(StringComparer.Ordinal).Count() != originals.Count
                    || !originals.All(o => definition.Options.Contains(o, StringComparer.Ordinal)))
                {
                    return OptionsError("Die Optionen passen nicht mehr zum gespeicherten Stand. Bitte neu laden.");
                }

                foreach (var removed in definition.Options.Except(originals, StringComparer.Ordinal))
                {
                    var condition = new CustomPropertyCondition(definition.Key, CustomPropertyMatch.Equals, PropertyValue.Of(removed));
                    var count = await CustomPropertyRules.CountRecordsAsync(db, definition.EntityType, condition, cancellationToken);
                    if (count > 0)
                    {
                        return CustomPropertyErrors.OptionInUse(removed, count);
                    }
                }

                foreach (var option in options.Where(o => o.Original is not null && o.Original != o.Name.Trim()))
                {
                    renames[option.Original!] = option.Name.Trim();
                }

                definition.ChangeOptions(options.Select(o => o.Name));
            }

            definition.Rename(label);

            var rewritten = 0;
            if (renames.Count > 0)
            {
                // All values are read before any is written, so swapped names (A → B, B → A) map correctly.
                var ids = db.RecordIdsWithCustomProperty(definition.EntityType, CustomPropertyCondition.HasValue(definition.Key));
                foreach (var record in await CustomPropertyRules.LoadRecordsAsync(db, definition.EntityType, ids, cancellationToken))
                {
                    if (record.CustomProperties[definition.Key] is PropertyValue.StringValue { Value: var value }
                        && renames.TryGetValue(value, out var renamed))
                    {
                        record.SetCustomProperty(definition, PropertyValue.Of(renamed));
                        rewritten++;
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            return new Result(definition.Id, definition.Label, definition.Options, rewritten);
        }

        private static ValidationError OptionsError(string message) =>
            new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [nameof(Command.Options)] = [message] });
    }
}
