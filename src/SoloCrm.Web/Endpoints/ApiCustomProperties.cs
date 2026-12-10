using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Web.Endpoints;

/// <summary>
/// Custom properties in the REST API (SPEC 5, 2.7): <c>customProperties</c> is an object key → value in its JSON shape
/// (text, number, <c>true</c>; dates as <c>YYYY-MM-DD</c>); empty properties are left out. Lists filter with
/// <c>customProperty=&lt;key&gt;:&lt;value&gt;</c> and <c>customProperty=&lt;key&gt;:*</c>.
/// </summary>
internal static class ApiCustomProperties
{
    public const string Field = "customProperties";
    public const string FilterParameter = "customProperty";

    /// <summary>The values that have a definition, in the order of the definitions.</summary>
    public static IReadOnlyDictionary<string, object> ToResponse(
        IReadOnlyList<PropertyDefinitionItem> definitions, IReadOnlyDictionary<string, PropertyValue>? values)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var response = new Dictionary<string, object>(StringComparer.Ordinal);
        if (values is null)
        {
            return response;
        }

        foreach (var definition in definitions)
        {
            if (values.TryGetValue(definition.Key, out var value))
            {
                response[definition.Key] = ToJson(value);
            }
        }

        return response;
    }

    public static IReadOnlyDictionary<string, object> ToResponse(GetCustomProperties.Result? result) =>
        result is null
            ? new Dictionary<string, object>()
            : result.Items
                .Where(i => i.Value is not null)
                .ToDictionary(i => i.Definition.Key, i => ToJson(i.Value!), StringComparer.Ordinal);

    /// <summary>
    /// Reads the <c>customProperties</c> object of a request: <c>null</c> and <c>false</c> clear a property; values
    /// of another shape are reported under <c>customProperties.&lt;key&gt;</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, PropertyValue?>? Parse(JsonNode? node, IDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (node is null)
        {
            return null;
        }

        if (node is not JsonObject properties)
        {
            errors[Field] = ["Erwartet ein Objekt aus Key und Wert."];
            return null;
        }

        var values = new Dictionary<string, PropertyValue?>(StringComparer.Ordinal);
        foreach (var (key, value) in properties)
        {
            switch (value?.GetValueKind())
            {
                case null or JsonValueKind.Null or JsonValueKind.False:
                    values[key] = null;
                    break;
                case JsonValueKind.True:
                    values[key] = PropertyValue.True;
                    break;
                case JsonValueKind.String:
                    values[key] = PropertyValue.Of(value.GetValue<string>());
                    break;
                case JsonValueKind.Number when value.AsValue().TryGetValue<decimal>(out var number):
                    values[key] = PropertyValue.Of(number);
                    break;
                default:
                    errors[$"{Field}.{key}"] = ["Ungültiger Wert: erwartet Text, Zahl, true, false oder null."];
                    break;
            }
        }

        return values;
    }

    /// <summary>
    /// Translates <c>customProperty</c> parameters into list filters; the value is read by the property's type
    /// (numbers with a dot, checkboxes as <c>true</c>/<c>false</c>). Returns a validation problem or <c>null</c>.
    /// </summary>
    public static IResult? ParseFilters(
        string[]? parameters, IReadOnlyList<PropertyDefinitionItem> definitions, out IReadOnlyList<CustomPropertyFilter> filters)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var result = new List<CustomPropertyFilter>();
        filters = result;
        var errors = new List<string>();
        foreach (var parameter in parameters ?? [])
        {
            var separator = parameter.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0)
            {
                errors.Add($"„{parameter}“: erwartet <key>:<wert> oder <key>:*.");
                continue;
            }

            var key = parameter[..separator];
            var text = parameter[(separator + 1)..];
            var definition = definitions.FirstOrDefault(d => d.Key == key);
            if (definition is null)
            {
                errors.Add($"Unbekanntes Feld „{key}“.");
                continue;
            }

            if (text == "*")
            {
                result.Add(new CustomPropertyFilter(key, CustomPropertyFilterKind.Filled));
            }
            else if (definition.Type == PropertyType.Boolean)
            {
                if (bool.TryParse(text, out var flag))
                {
                    result.Add(new CustomPropertyFilter(key, flag ? CustomPropertyFilterKind.Filled : CustomPropertyFilterKind.Empty));
                }
                else
                {
                    errors.Add($"„{key}“: erwartet true oder false.");
                }
            }
            else if (definition.Type == PropertyType.Number)
            {
                if (decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                {
                    result.Add(new CustomPropertyFilter(key, CustomPropertyFilterKind.Equals, PropertyValue.Of(number)));
                }
                else
                {
                    errors.Add($"„{key}“: erwartet eine Zahl mit Punkt als Dezimaltrennzeichen.");
                }
            }
            else
            {
                result.Add(new CustomPropertyFilter(key, CustomPropertyFilterKind.Equals, PropertyValue.Of(text)));
            }
        }

        return errors.Count == 0
            ? null
            : ApiResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { [FilterParameter] = [.. errors] });
    }

    /// <summary>The definitions of one entity type; empty if they cannot be read.</summary>
    public static async Task<IReadOnlyList<PropertyDefinitionItem>> DefinitionsAsync(
        IQueryHandler<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result> getDefinitions,
        PropertyEntityType entityType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getDefinitions);
        var result = await getDefinitions.Handle(new GetPropertyDefinitions.Query(entityType), cancellationToken);
        return result.IsSuccess ? result.Value.Items : [];
    }

    /// <summary>The values of a record, for detail responses and <c>"customProperties": null</c> in a PATCH.</summary>
    public static async Task<GetCustomProperties.Result?> ValuesAsync(
        IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> getValues,
        PropertyEntityType entityType,
        Guid id,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getValues);
        var result = await getValues.Handle(new GetCustomProperties.Query(entityType, id), cancellationToken);
        return result.IsSuccess ? result.Value : null;
    }

    /// <summary>
    /// The custom property changes of a merge patch: a missing member changes nothing, <c>null</c> clears all values,
    /// an object patches per key.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, PropertyValue?>?> PatchAsync(
        JsonObject? body,
        MergePatch patch,
        IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> getValues,
        PropertyEntityType entityType,
        Guid id,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(patch);
        if (body is null || !body.TryGetPropertyValue(Field, out var node))
        {
            return null;
        }

        if (node is null)
        {
            var current = await ValuesAsync(getValues, entityType, id, cancellationToken);
            return current?.Items
                .Where(i => i.Value is not null)
                .ToDictionary(i => i.Definition.Key, _ => (PropertyValue?)null, StringComparer.Ordinal);
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var values = Parse(node, errors);
        foreach (var (field, messages) in errors)
        {
            patch.AddError(field, messages);
        }

        return values;
    }

    private static object ToJson(PropertyValue value) => value switch
    {
        PropertyValue.StringValue text => text.Value,
        PropertyValue.NumberValue number => number.Value,
        _ => true,
    };
}
