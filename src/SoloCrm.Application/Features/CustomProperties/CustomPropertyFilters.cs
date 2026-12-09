using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.Common;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

public enum CustomPropertyFilterKind
{
    /// <summary>The value equals <see cref="CustomPropertyFilter.Value"/>; text, long text and URLs regardless of case.</summary>
    Equals,

    /// <summary>The record has a value („ausgefüllt“; for checkboxes „ja“).</summary>
    Filled,

    /// <summary>The record has no value („leer“; for checkboxes „nein“).</summary>
    Empty,
}

/// <summary>A list filter on one custom property (SPEC 2.7); several filters are AND-combined.</summary>
public sealed record CustomPropertyFilter(string Key, CustomPropertyFilterKind Kind, PropertyValue? Value = null);

internal static class CustomPropertyFilters
{
    /// <summary>The validation key under which filter errors are reported.</summary>
    public const string ErrorKey = "CustomPropertyFilters";

    /// <summary>Restricts <paramref name="source"/> to the records matching all filters, or reports the first invalid filter.</summary>
    public static async Task<Result<IQueryable<T>>> ApplyAsync<T>(
        ICrmDbContext db,
        IQueryable<T> source,
        PropertyEntityType entityType,
        IReadOnlyCollection<CustomPropertyFilter>? filters,
        CancellationToken cancellationToken)
        where T : Entity
    {
        if (filters is not { Count: > 0 })
        {
            return Result<IQueryable<T>>.Success(source);
        }

        var keys = filters.Select(f => f.Key).ToList();
        var definitions = await db.PropertyDefinitions
            .AsNoTracking()
            .Where(d => d.EntityType == entityType && keys.Contains(d.Key))
            .ToDictionaryAsync(d => d.Key, StringComparer.Ordinal, cancellationToken);

        foreach (var filter in filters)
        {
            if (!definitions.TryGetValue(filter.Key, out var definition))
            {
                return Invalid($"Unbekanntes Feld „{filter.Key}“.");
            }

            switch (filter.Kind)
            {
                case CustomPropertyFilterKind.Filled:
                    var filled = db.RecordIdsWithCustomProperty(entityType, CustomPropertyCondition.HasValue(definition.Key));
                    source = source.Where(r => filled.Contains(r.Id));
                    break;

                case CustomPropertyFilterKind.Empty:
                    var withValue = db.RecordIdsWithCustomProperty(entityType, CustomPropertyCondition.HasValue(definition.Key));
                    source = source.Where(r => !withValue.Contains(r.Id));
                    break;

                case CustomPropertyFilterKind.Equals:
                    if (filter.Value is null
                        || !definition.Format.TryNormalize(filter.Value, out var value, out var error)
                        || value is null)
                    {
                        return Invalid($"Ungültiger Wert für „{definition.Label}“.");
                    }

                    var match = definition.Type is PropertyType.Text or PropertyType.LongText or PropertyType.Url
                        ? CustomPropertyMatch.EqualsIgnoreCase
                        : CustomPropertyMatch.Equals;
                    var equal = db.RecordIdsWithCustomProperty(entityType, new CustomPropertyCondition(definition.Key, match, value));
                    source = source.Where(r => equal.Contains(r.Id));
                    break;

                default:
                    return Invalid("Unbekannte Filterbedingung.");
            }
        }

        return Result<IQueryable<T>>.Success(source);
    }

    private static ValidationError Invalid(string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [ErrorKey] = [message] });
}
