namespace SoloCrm.Domain.CustomProperties;

/// <summary>Why a value does not fit a <see cref="PropertyFormat"/> (SPEC 2.7).</summary>
public enum PropertyValueError
{
    /// <summary>The JSON shape does not match the type, e.g. a number for a text property.</summary>
    WrongType,

    /// <summary>Text, long text or URL exceed their maximum length.</summary>
    TooLong,

    /// <summary>A number with more than <see cref="PropertyFormat.NumberMaxDecimals"/> decimal places.</summary>
    TooManyDecimals,

    /// <summary>A number whose absolute value is not below <see cref="PropertyFormat.NumberLimit"/>.</summary>
    OutOfRange,

    /// <summary>Text that is not a date in the form <c>YYYY-MM-DD</c>.</summary>
    InvalidDate,

    /// <summary>Text that is none of the options.</summary>
    UnknownOption,

    /// <summary>Text that is not an absolute http or https URL.</summary>
    InvalidUrl,
}
