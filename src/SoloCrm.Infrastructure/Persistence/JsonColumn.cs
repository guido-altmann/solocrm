using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Infrastructure.Persistence;

/// <summary>
/// Value converters and comparers for values stored as jsonb. The JSON is produced explicitly with
/// System.Text.Json so the stored shape does not depend on provider-specific POCO mapping.
/// </summary>
internal static class JsonColumn
{
    public const string ColumnType = "jsonb";

    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Custom properties as a JSON object of strings, numbers and <c>true</c> (ADR-018). Other JSON values (written past
    /// the application) are ignored when reading.
    /// </summary>
    public static ValueConverter<IReadOnlyDictionary<string, PropertyValue>, string> CustomPropertiesConverter { get; } = new(
        v => WriteCustomProperties(v),
        v => ReadCustomProperties(v));

    public static ValueComparer<IReadOnlyDictionary<string, PropertyValue>> CustomPropertiesComparer { get; } = new(
        (a, b) => a!.Count == b!.Count && !a.Except(b).Any(),
        v => v.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
        v => new Dictionary<string, PropertyValue>(v, StringComparer.Ordinal));

    public static ValueConverter<IReadOnlyList<T>, string> ListConverter<T>() => new(
        v => JsonSerializer.Serialize(v, Options),
        v => JsonSerializer.Deserialize<List<T>>(v, Options) ?? new List<T>());

    public static ValueComparer<IReadOnlyList<T>> ListComparer<T>() => new(
        (a, b) => a!.SequenceEqual(b!),
        v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
        v => v.ToList());

    /// <summary>The JSON of the custom properties in the order of <paramref name="values"/>.</summary>
    public static string WriteCustomProperties(IReadOnlyDictionary<string, PropertyValue> values)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in values)
            {
                switch (value)
                {
                    case PropertyValue.StringValue text:
                        writer.WriteString(key, text.Value);
                        break;
                    case PropertyValue.NumberValue number:
                        writer.WriteNumber(key, number.Value);
                        break;
                    case PropertyValue.TrueValue:
                        writer.WriteBoolean(key, true);
                        break;
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static Dictionary<string, PropertyValue> ReadCustomProperties(string json)
    {
        var values = new Dictionary<string, PropertyValue>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return values;
        }

        foreach (var property in document.RootElement.EnumerateObject())
        {
            PropertyValue? value = property.Value.ValueKind switch
            {
                JsonValueKind.String => PropertyValue.Of(property.Value.GetString()!),
                JsonValueKind.Number when property.Value.TryGetDecimal(out var number) => PropertyValue.Of(number),
                JsonValueKind.True => PropertyValue.True,
                _ => null,
            };
            if (value is not null)
            {
                values[property.Name] = value;
            }
        }

        return values;
    }
}
