using System.Globalization;

namespace SoloCrm.Domain.CustomProperties;

/// <summary>
/// A custom property value in its JSON shape (ADR-018): text, number or <c>true</c>. A date is text in the form
/// <c>YYYY-MM-DD</c>; only the <see cref="PropertyFormat"/> of the property gives a value its meaning, because the
/// stored JSON cannot tell a date from text. Immutable with value equality, so the change tracker compares values.
/// </summary>
public abstract record PropertyValue
{
    public const string DateFormat = "yyyy-MM-dd";

    private PropertyValue()
    {
    }

    public static PropertyValue True { get; } = new TrueValue();

    public static PropertyValue Of(string value) => new StringValue(value);

    public static PropertyValue Of(decimal value) => new NumberValue(value);

    public static PropertyValue Of(DateOnly value) => new StringValue(value.ToString(DateFormat, CultureInfo.InvariantCulture));

    /// <summary>Culture-independent text of the value: the text itself, the number with a dot, or <c>true</c>.</summary>
    public abstract string ToInvariantString();

    /// <summary>A text value (also a date, select option or URL).</summary>
    public sealed record StringValue : PropertyValue
    {
        public StringValue(string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            Value = value;
        }

        public string Value { get; }

        public override string ToInvariantString() => Value;
    }

    /// <summary>A number.</summary>
    public sealed record NumberValue(decimal Value) : PropertyValue
    {
        public override string ToInvariantString() => Value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A checked checkbox.</summary>
    public sealed record TrueValue : PropertyValue
    {
        internal TrueValue()
        {
        }

        public override string ToInvariantString() => "true";
    }
}
