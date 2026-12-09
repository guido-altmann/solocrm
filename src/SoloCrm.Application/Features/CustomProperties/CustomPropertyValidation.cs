using FluentValidation;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

internal static class CustomPropertyValidation
{
    public static IRuleBuilderOptions<T, string?> ValidPropertyLabel<T>(this IRuleBuilder<T, string?> rule) =>
        rule
            .NotEmpty()
            .WithMessage("Bitte eine Bezeichnung angeben.")
            .Must(label => label is null || label.Trim().Length <= PropertyDefinition.LabelMaxLength)
            .WithMessage($"Die Bezeichnung darf höchstens {PropertyDefinition.LabelMaxLength} Zeichen lang sein.");

    /// <summary>The rules of <see cref="PropertyFormat.NormalizeOptions"/> as messages.</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<string>?> ValidOptions<T>(this IRuleBuilder<T, IReadOnlyList<string>?> rule) =>
        rule
            .Must(options => options is { Count: >= 1 and <= PropertyFormat.MaxOptions })
            .WithMessage($"Eine Auswahlliste braucht 1 bis {PropertyFormat.MaxOptions} Optionen.")
            .Must(options => options is null || options.All(o => !string.IsNullOrWhiteSpace(o)))
            .WithMessage("Optionen dürfen nicht leer sein.")
            .Must(options => options is null || options.All(o => o is null || o.Trim().Length <= PropertyFormat.OptionMaxLength))
            .WithMessage($"Eine Option darf höchstens {PropertyFormat.OptionMaxLength} Zeichen lang sein.")
            .Must(options => options is null
                || options.Where(o => o is not null).Select(o => o.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                    == options.Count(o => o is not null))
            .WithMessage("Jede Option darf nur einmal vorkommen.");
}
