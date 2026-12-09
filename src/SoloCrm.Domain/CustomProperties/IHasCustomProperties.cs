namespace SoloCrm.Domain.CustomProperties;

/// <summary>An entity with custom properties, stored as jsonb (SPEC 2.7, ADR-018).</summary>
public interface IHasCustomProperties
{
    /// <summary>Key → value; blank values are not stored.</summary>
    IReadOnlyDictionary<string, PropertyValue> CustomProperties { get; }
}
