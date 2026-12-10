using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Abstractions;

/// <summary>How <see cref="CustomPropertyCondition"/> compares a stored custom property value (SPEC 2.7).</summary>
public enum CustomPropertyMatch
{
    /// <summary>The record has a value for the key.</summary>
    HasValue,

    /// <summary>The stored JSON value equals the value (jsonb containment, so <c>1.5</c> equals <c>1.50</c>).</summary>
    Equals,

    /// <summary>The stored text equals the text regardless of case.</summary>
    EqualsIgnoreCase,
}

/// <summary>A condition on one custom property, evaluated in the database by <see cref="ICrmDbContext.RecordIdsWithCustomProperty"/>.</summary>
public sealed record CustomPropertyCondition(string Key, CustomPropertyMatch Match, PropertyValue? Value = null)
{
    public static CustomPropertyCondition HasValue(string key) => new(key, CustomPropertyMatch.HasValue);
}
