using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>A custom property definition as shown in the settings and next to the values (SPEC 2.7).</summary>
public sealed record PropertyDefinitionItem(
    Guid Id,
    PropertyEntityType EntityType,
    string Key,
    string Label,
    PropertyType Type,
    IReadOnlyList<string> Options,
    int SortOrder,
    bool IsSystem);

public static class CustomPropertyErrors
{
    public static Error NotFound { get; } =
        Error.NotFound("CustomProperty.NotFound", "Das Feld wurde nicht gefunden.");

    public static Error RecordNotFound { get; } =
        Error.NotFound("CustomProperty.RecordNotFound", "Der Datensatz wurde nicht gefunden.");

    public static Error DuplicateLabel { get; } =
        Error.Conflict("CustomProperty.DuplicateLabel", "Ein Feld mit dieser Bezeichnung existiert bereits.");

    public static Error LimitReached { get; } = Error.Conflict(
        "CustomProperty.LimitReached", $"Es sind höchstens {PropertyDefinition.MaxPerEntityType} Felder je Datensatztyp möglich.");

    public static Error SystemProperty { get; } =
        Error.Conflict("CustomProperty.SystemProperty", "Systemfelder lassen sich nicht löschen.");

    public static Error IncompleteOrder { get; } = Error.Failure(
        "CustomProperty.IncompleteOrder", "Die Reihenfolge muss jedes Feld des Datensatztyps genau einmal enthalten.");

    public static Error OptionInUse(string option, int count) => Error.Conflict(
        "CustomProperty.OptionInUse",
        $"Die Option „{option}“ wird noch bei {count} {(count == 1 ? "Datensatz" : "Datensätzen")} verwendet.");
}

internal static class CustomPropertyRules
{
    /// <summary>German message for a value that does not fit its property.</summary>
    public static string Message(PropertyValueError error) => error switch
    {
        PropertyValueError.WrongType => "Der Wert passt nicht zum Typ des Feldes.",
        PropertyValueError.TooLong => "Der Wert ist zu lang.",
        PropertyValueError.TooManyDecimals => $"Höchstens {PropertyFormat.NumberMaxDecimals} Nachkommastellen.",
        PropertyValueError.OutOfRange => "Der Betrag muss kleiner als eine Billion sein.",
        PropertyValueError.InvalidDate => "Bitte ein gültiges Datum angeben.",
        PropertyValueError.UnknownOption => "Bitte eine der Optionen wählen.",
        PropertyValueError.InvalidUrl => "Bitte eine vollständige Adresse mit http:// oder https:// angeben.",
        _ => "Der Wert ist ungültig.",
    };

    public static ValidationError ValueError(string field, PropertyValueError error) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [Message(error)] });

    public static IQueryable<PropertyDefinitionItem> Items(IQueryable<PropertyDefinition> definitions) =>
        definitions
            .OrderBy(d => d.EntityType)
            .ThenBy(d => d.SortOrder)
            .ThenBy(d => d.Label)
            .Select(d => new PropertyDefinitionItem(d.Id, d.EntityType, d.Key, d.Label, d.Type, d.Options, d.SortOrder, d.IsSystem));

    /// <summary>The label column is case-insensitive (citext); the unique index is the safety net for concurrent writes.</summary>
    public static Task<bool> IsLabelTakenAsync(
        ICrmDbContext db, PropertyEntityType entityType, string label, Guid? exceptId, CancellationToken cancellationToken) =>
        db.PropertyDefinitions.AnyAsync(
            d => d.EntityType == entityType && d.Label == label && d.Id != exceptId, cancellationToken);

    /// <summary>The records of <paramref name="entityType"/> with an id in <paramref name="ids"/>, tracked for changes.</summary>
    public static async Task<List<IHasCustomProperties>> LoadRecordsAsync(
        ICrmDbContext db, PropertyEntityType entityType, IQueryable<Guid> ids, CancellationToken cancellationToken) =>
        entityType switch
        {
            PropertyEntityType.Contact =>
                [.. await db.Contacts.Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken)],
            PropertyEntityType.Organization =>
                [.. await db.Organizations.Where(o => ids.Contains(o.Id)).ToListAsync(cancellationToken)],
            _ => [.. await db.Opportunities.Where(o => ids.Contains(o.Id)).ToListAsync(cancellationToken)],
        };

    public static async Task<IHasCustomProperties?> FindRecordAsync(
        ICrmDbContext db, PropertyEntityType entityType, Guid id, CancellationToken cancellationToken) =>
        entityType switch
        {
            PropertyEntityType.Contact => await db.Contacts.SingleOrDefaultAsync(c => c.Id == id, cancellationToken),
            PropertyEntityType.Organization => await db.Organizations.SingleOrDefaultAsync(o => o.Id == id, cancellationToken),
            _ => await db.Opportunities.SingleOrDefaultAsync(o => o.Id == id, cancellationToken),
        };

    public static Task<int> CountRecordsAsync(
        ICrmDbContext db, PropertyEntityType entityType, CustomPropertyCondition condition, CancellationToken cancellationToken) =>
        db.RecordIdsWithCustomProperty(entityType, condition).CountAsync(cancellationToken);
}
