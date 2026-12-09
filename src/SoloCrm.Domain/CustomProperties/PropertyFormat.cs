using System.Globalization;

namespace SoloCrm.Domain.CustomProperties;

/// <summary>
/// What values a custom property accepts: its type and, for <see cref="PropertyType.Select"/>, its options
/// (SPEC 2.7). Checks and normalizes values the same way for user-defined and system properties.
/// </summary>
public sealed record PropertyFormat
{
    public const int TextMaxLength = 500;
    public const int LongTextMaxLength = 10_000;
    public const int UrlMaxLength = 500;
    public const int NumberMaxDecimals = 4;
    public const int MaxOptions = 50;
    public const int OptionMaxLength = 100;

    /// <summary>Exclusive bound for the absolute value of a number.</summary>
    public const decimal NumberLimit = 1_000_000_000_000m;

    private PropertyFormat(PropertyType type, IReadOnlyList<string> options)
    {
        Type = type;
        Options = options;
    }

    public PropertyType Type { get; }

    /// <summary>The options of a <see cref="PropertyType.Select"/> property in their order; empty for other types.</summary>
    public IReadOnlyList<string> Options { get; }

    /// <exception cref="ArgumentException">Unknown type, options for a type other than select, or invalid options.</exception>
    public static PropertyFormat Create(PropertyType type, IEnumerable<string>? options = null)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown property type.");
        }

        var list = options?.ToList() ?? [];
        if (type != PropertyType.Select)
        {
            return list.Count == 0
                ? new PropertyFormat(type, [])
                : throw new ArgumentException("Only select properties have options.", nameof(options));
        }

        return new PropertyFormat(type, NormalizeOptions(list));
    }

    /// <summary>
    /// Trims the options and checks count (1 to <see cref="MaxOptions"/>), length and uniqueness regardless of case.
    /// </summary>
    /// <exception cref="ArgumentException">The options break one of the rules.</exception>
    public static IReadOnlyList<string> NormalizeOptions(IEnumerable<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var normalized = new List<string>();
        foreach (var option in options)
        {
            if (string.IsNullOrWhiteSpace(option))
            {
                throw new ArgumentException("An option must not be blank.", nameof(options));
            }

            var trimmed = option.Trim();
            if (trimmed.Length > OptionMaxLength)
            {
                throw new ArgumentException($"An option has at most {OptionMaxLength} characters.", nameof(options));
            }

            if (normalized.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"The option '{trimmed}' occurs twice.", nameof(options));
            }

            normalized.Add(trimmed);
        }

        return normalized.Count is >= 1 and <= MaxOptions
            ? normalized.AsReadOnly()
            : throw new ArgumentException($"A select property has 1 to {MaxOptions} options.", nameof(options));
    }

    /// <summary>
    /// Checks <paramref name="value"/> against the format and normalizes it: trims text, unifies line breaks of long
    /// text to <c>\n</c>, drops trailing zeros of numbers, writes options in their own spelling. Blank text is no value.
    /// </summary>
    /// <param name="normalized">The value to store, or <c>null</c> when the input is blank, i.e. clears the property.</param>
    /// <param name="error">Why the value does not fit; only meaningful when the method returns <c>false</c>.</param>
    public bool TryNormalize(PropertyValue value, out PropertyValue? normalized, out PropertyValueError error)
    {
        ArgumentNullException.ThrowIfNull(value);
        normalized = null;
        error = default;

        if (value is PropertyValue.StringValue { Value: var raw } && string.IsNullOrWhiteSpace(raw))
        {
            // Blank text clears every property that holds text; numbers and checkboxes never hold text.
            return Type is PropertyType.Number or PropertyType.Boolean
                ? Fail(PropertyValueError.WrongType, out error)
                : true;
        }

        var result = (Type, value) switch
        {
            (PropertyType.Text, PropertyValue.StringValue s) => NormalizeText(s.Value.Trim(), TextMaxLength),
            (PropertyType.LongText, PropertyValue.StringValue s) =>
                NormalizeText(s.Value.ReplaceLineEndings("\n").Trim(), LongTextMaxLength),
            (PropertyType.Number, PropertyValue.NumberValue n) => NormalizeNumber(n.Value),
            (PropertyType.Date, PropertyValue.StringValue s) => NormalizeDate(s.Value.Trim()),
            (PropertyType.Boolean, PropertyValue.TrueValue) => (PropertyValue.True, null),
            (PropertyType.Select, PropertyValue.StringValue s) => NormalizeOption(s.Value.Trim()),
            (PropertyType.Url, PropertyValue.StringValue s) => NormalizeUrl(s.Value.Trim()),
            _ => (null, PropertyValueError.WrongType),
        };

        if (result.Error is { } failure)
        {
            return Fail(failure, out error);
        }

        normalized = result.Value;
        return true;
    }

    public bool Equals(PropertyFormat? other) =>
        other is not null && Type == other.Type && Options.SequenceEqual(other.Options, StringComparer.Ordinal);

    public override int GetHashCode() =>
        Options.Aggregate(Type.GetHashCode(), (hash, option) => HashCode.Combine(hash, StringComparer.Ordinal.GetHashCode(option)));

    private static bool Fail(PropertyValueError failure, out PropertyValueError error)
    {
        error = failure;
        return false;
    }

    private static (PropertyValue? Value, PropertyValueError? Error) NormalizeText(string text, int maxLength) =>
        text.Length <= maxLength ? (PropertyValue.Of(text), null) : (null, PropertyValueError.TooLong);

    private static (PropertyValue? Value, PropertyValueError? Error) NormalizeNumber(decimal number)
    {
        if (Math.Abs(number) >= NumberLimit)
        {
            return (null, PropertyValueError.OutOfRange);
        }

        // Scale is the number of stored decimal places; trailing zeros (1.50m) count, so compare after rounding.
        return decimal.Round(number, NumberMaxDecimals) == number
            ? (PropertyValue.Of(number / 1.0000000000000000000000000000m), null)
            : (null, PropertyValueError.TooManyDecimals);
    }

    private static (PropertyValue? Value, PropertyValueError? Error) NormalizeDate(string text) =>
        DateOnly.TryParseExact(text, PropertyValue.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? (PropertyValue.Of(date), null)
            : (null, PropertyValueError.InvalidDate);

    private (PropertyValue? Value, PropertyValueError? Error) NormalizeOption(string text) =>
        Options.FirstOrDefault(o => string.Equals(o, text, StringComparison.OrdinalIgnoreCase)) is { } option
            ? (PropertyValue.Of(option), null)
            : (null, PropertyValueError.UnknownOption);

    private static (PropertyValue? Value, PropertyValueError? Error) NormalizeUrl(string text)
    {
        if (text.Length > UrlMaxLength)
        {
            return (null, PropertyValueError.TooLong);
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrEmpty(uri.Host)
                ? (PropertyValue.Of(text), null)
                : (null, PropertyValueError.InvalidUrl);
    }
}
