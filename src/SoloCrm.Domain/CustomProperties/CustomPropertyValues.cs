namespace SoloCrm.Domain.CustomProperties;

/// <summary>Changes to <see cref="IHasCustomProperties.CustomProperties"/> (SPEC 2.7).</summary>
public static class CustomPropertyValues
{
    public static IReadOnlyDictionary<string, PropertyValue> Empty { get; } = new Dictionary<string, PropertyValue>();

    /// <summary>
    /// A copy with the normalized value set, or the key removed for <c>null</c> or a blank value. Entities assign the
    /// copy, so the change tracker sees the jsonb value as modified.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The property belongs to another entity type, or the value does not fit its format; use cases check this with
    /// <see cref="PropertyFormat.TryNormalize"/> first.
    /// </exception>
    public static IReadOnlyDictionary<string, PropertyValue> With(
        IReadOnlyDictionary<string, PropertyValue> values,
        PropertyEntityType entityType,
        ICustomProperty property,
        PropertyValue? value)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(property);
        if (property.EntityType != entityType)
        {
            throw new ArgumentException(
                $"The property '{property.Key}' belongs to {property.EntityType}, not {entityType}.", nameof(property));
        }

        PropertyValue? normalized = null;
        if (value is not null && !property.Format.TryNormalize(value, out normalized, out var error))
        {
            throw new ArgumentException($"The value does not fit the property '{property.Key}': {error}.", nameof(value));
        }

        var copy = new Dictionary<string, PropertyValue>(values, StringComparer.Ordinal);
        if (normalized is null)
        {
            copy.Remove(property.Key);
        }
        else
        {
            copy[property.Key] = normalized;
        }

        return copy;
    }
}
