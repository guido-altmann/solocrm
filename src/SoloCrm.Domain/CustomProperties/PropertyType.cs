namespace SoloCrm.Domain.CustomProperties;

/// <summary>Type of a custom property (SPEC 2.7); fixed once the property exists.</summary>
public enum PropertyType
{
    /// <summary>Single line, at most <see cref="PropertyFormat.TextMaxLength"/> characters.</summary>
    Text,

    /// <summary>Multiple lines, at most <see cref="PropertyFormat.LongTextMaxLength"/> characters.</summary>
    LongText,

    /// <summary>Decimal number with at most <see cref="PropertyFormat.NumberMaxDecimals"/> decimal places.</summary>
    Number,

    /// <summary>Date without time, stored as text <c>YYYY-MM-DD</c>.</summary>
    Date,

    /// <summary>Checkbox; only <c>true</c> is stored, unchecked means no value.</summary>
    Boolean,

    /// <summary>One of the property's options, stored in the option's spelling.</summary>
    Select,

    /// <summary>Absolute http or https URL.</summary>
    Url,
}
