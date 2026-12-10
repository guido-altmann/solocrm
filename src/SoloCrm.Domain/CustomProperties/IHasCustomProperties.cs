namespace SoloCrm.Domain.CustomProperties;

/// <summary>An entity with custom properties, stored as jsonb (SPEC 2.7, ADR-018).</summary>
public interface IHasCustomProperties
{
    /// <summary>Key → value; blank values are not stored.</summary>
    IReadOnlyDictionary<string, PropertyValue> CustomProperties { get; }

    /// <summary>Sets or removes (<c>null</c> or blank) the value of a custom property of this entity type.</summary>
    /// <exception cref="ArgumentException">The property belongs to another entity type or the value does not fit it.</exception>
    void SetCustomProperty(ICustomProperty property, PropertyValue? value);
}
