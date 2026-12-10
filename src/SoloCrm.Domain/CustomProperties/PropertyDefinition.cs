using SoloCrm.Domain.Common;

namespace SoloCrm.Domain.CustomProperties;

/// <summary>
/// A custom property defined in the settings for one entity type (SPEC 2.7, ADR-018). Key and type are fixed once
/// created, because stored values and API clients depend on them. Uniqueness of key and label per entity type and the
/// limit of <see cref="MaxPerEntityType"/> definitions are enforced by the use cases and the database.
/// </summary>
public sealed class PropertyDefinition : Entity, IAuditable, ICustomProperty
{
    public const int LabelMaxLength = 100;
    public const int MaxPerEntityType = 50;

    private PropertyFormat? _format;

    // Required by EF Core.
    private PropertyDefinition()
    {
        Key = null!;
        Label = null!;
        Options = [];
    }

    private PropertyDefinition(
        PropertyEntityType entityType, string key, string label, PropertyFormat format, int sortOrder, bool isSystem)
    {
        EntityType = entityType;
        Key = key;
        Label = label;
        Type = format.Type;
        Options = format.Options;
        SortOrder = sortOrder;
        IsSystem = isSystem;
        _format = format;
    }

    public PropertyEntityType EntityType { get; private set; }

    public string Key { get; private set; }

    public string Label { get; private set; }

    public PropertyType Type { get; private set; }

    /// <summary>Options of a <see cref="PropertyType.Select"/> property in their order; empty otherwise.</summary>
    public IReadOnlyList<string> Options { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>One of the <see cref="SystemProperties"/>: code writes it, so it cannot be deleted.</summary>
    public bool IsSystem { get; private set; }

    public PropertyFormat Format => _format ??= PropertyFormat.Create(Type, Options);

    /// <exception cref="ArgumentException">Invalid key, label, type or options.</exception>
    public static PropertyDefinition Create(
        PropertyEntityType entityType,
        string key,
        string label,
        PropertyType type,
        IEnumerable<string>? options,
        int sortOrder)
    {
        RequireEntityType(entityType);
        if (!PropertyKey.IsValid(key))
        {
            throw new ArgumentException($"'{key}' is not a valid property key.", nameof(key));
        }

        return new PropertyDefinition(
            entityType, key, NormalizeLabel(label), PropertyFormat.Create(type, options), sortOrder, isSystem: false);
    }

    /// <summary>The definition of a system property, e.g. for tests and the seed data of the database.</summary>
    public static PropertyDefinition CreateSystem(SystemProperty property, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(property);
        return new PropertyDefinition(
            property.EntityType, property.Key, property.Label, property.Format, sortOrder, isSystem: true);
    }

    public void Rename(string label) => Label = NormalizeLabel(label);

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;

    /// <summary>
    /// Replaces the options of a select property. Rewriting values of renamed options and refusing to remove options
    /// still in use is up to the use case, which knows the records.
    /// </summary>
    /// <exception cref="InvalidOperationException">The property is not a select property.</exception>
    /// <exception cref="ArgumentException">The options break the rules of <see cref="PropertyFormat.NormalizeOptions"/>.</exception>
    public void ChangeOptions(IEnumerable<string> options)
    {
        if (Type != PropertyType.Select)
        {
            throw new InvalidOperationException("Only select properties have options.");
        }

        var format = PropertyFormat.Create(Type, options);
        Options = format.Options;
        _format = format;
    }

    /// <summary>Trims the label and checks its length (1 to <see cref="LabelMaxLength"/>).</summary>
    public static string NormalizeLabel(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            throw new ArgumentException("A property requires a label.", nameof(label));
        }

        var trimmed = label.Trim();
        return trimmed.Length <= LabelMaxLength
            ? trimmed
            : throw new ArgumentException($"A label has at most {LabelMaxLength} characters.", nameof(label));
    }

    private static void RequireEntityType(PropertyEntityType entityType)
    {
        if (!Enum.IsDefined(entityType))
        {
            throw new ArgumentOutOfRangeException(nameof(entityType), entityType, "Unknown entity type.");
        }
    }
}
