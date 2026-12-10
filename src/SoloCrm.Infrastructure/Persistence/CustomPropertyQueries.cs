using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Infrastructure.Persistence;

/// <summary>
/// Conditions on the jsonb column <c>custom_properties</c> (SPEC 2.7, ADR-018). <c>?</c> and <c>@&gt;</c> use the GIN
/// index; the case-insensitive text comparison filters the rows that have the key.
/// </summary>
internal static class CustomPropertyQueries
{
    public static IQueryable<Guid> RecordIds(DbContext context, PropertyEntityType entityType, CustomPropertyCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var key = condition.Key;
        var database = context.Database;

        // Table names cannot be parameters; they come from this fixed switch, never from input.
        return (entityType, condition.Match) switch
        {
            (_, CustomPropertyMatch.HasValue) => entityType switch
            {
                PropertyEntityType.Contact => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM contacts WHERE custom_properties ? {key}"""),
                PropertyEntityType.Organization => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM organizations WHERE custom_properties ? {key}"""),
                _ => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM opportunities WHERE custom_properties ? {key}"""),
            },
            (_, CustomPropertyMatch.Equals) => Contained(database, entityType, Json(key, Require(condition))),
            _ => TextEquals(database, entityType, key, Require(condition) is PropertyValue.StringValue text
                ? text.Value
                : throw new ArgumentException("A case-insensitive comparison needs a text value.", nameof(condition))),
        };
    }

    public static IQueryable<string> StoredKeys(DbContext context, PropertyEntityType entityType) =>
        entityType switch
        {
            PropertyEntityType.Contact => context.Database.SqlQuery<string>($"""SELECT DISTINCT jsonb_object_keys(custom_properties) AS "Value" FROM contacts"""),
            PropertyEntityType.Organization => context.Database.SqlQuery<string>($"""SELECT DISTINCT jsonb_object_keys(custom_properties) AS "Value" FROM organizations"""),
            _ => context.Database.SqlQuery<string>($"""SELECT DISTINCT jsonb_object_keys(custom_properties) AS "Value" FROM opportunities"""),
        };

    private static IQueryable<Guid> Contained(DatabaseFacade database, PropertyEntityType entityType, string json) =>
        entityType switch
        {
            PropertyEntityType.Contact => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM contacts WHERE custom_properties @> {json}::jsonb"""),
            PropertyEntityType.Organization => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM organizations WHERE custom_properties @> {json}::jsonb"""),
            _ => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM opportunities WHERE custom_properties @> {json}::jsonb"""),
        };

    private static IQueryable<Guid> TextEquals(DatabaseFacade database, PropertyEntityType entityType, string key, string text) =>
        entityType switch
        {
            PropertyEntityType.Contact => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM contacts WHERE custom_properties ? {key} AND lower(custom_properties ->> {key}) = lower({text})"""),
            PropertyEntityType.Organization => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM organizations WHERE custom_properties ? {key} AND lower(custom_properties ->> {key}) = lower({text})"""),
            _ => database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM opportunities WHERE custom_properties ? {key} AND lower(custom_properties ->> {key}) = lower({text})"""),
        };

    private static PropertyValue Require(CustomPropertyCondition condition) =>
        condition.Value ?? throw new ArgumentException("The comparison needs a value.", nameof(condition));

    private static string Json(string key, PropertyValue value) =>
        JsonColumn.WriteCustomProperties(new Dictionary<string, PropertyValue> { [key] = value });
}
