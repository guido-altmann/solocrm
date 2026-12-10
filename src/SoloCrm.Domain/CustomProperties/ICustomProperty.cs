namespace SoloCrm.Domain.CustomProperties;

/// <summary>
/// A custom property an entity can store a value for: a user-defined <see cref="PropertyDefinition"/> or one of the
/// fixed <see cref="SystemProperties"/> that code writes (SPEC 2.7).
/// </summary>
public interface ICustomProperty
{
    PropertyEntityType EntityType { get; }

    string Key { get; }

    PropertyFormat Format { get; }
}
