using System.Globalization;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Web.Components.Shared;

/// <summary>Display and editor conversions of custom property values (SPEC 2.7) for the German UI.</summary>
public static class CustomPropertyText
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>The value as shown: numbers with German separators, dates as „dd.MM.yyyy“, checkboxes as „Ja“.</summary>
    public static string Display(PropertyType type, PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return (type, value) switch
        {
            (_, PropertyValue.NumberValue number) => number.Value.ToString("#,##0.####", German),
            (PropertyType.Date, PropertyValue.StringValue text) when AsDate(text) is { } date => Formats.Date(date),
            (_, PropertyValue.TrueValue) => "Ja",
            _ => value.ToInvariantString(),
        };
    }

    public static string? AsText(PropertyValue? value) => (value as PropertyValue.StringValue)?.Value;

    public static decimal? AsNumber(PropertyValue? value) => (value as PropertyValue.NumberValue)?.Value;

    public static DateOnly? AsDate(PropertyValue? value) =>
        value is PropertyValue.StringValue text
        && DateOnly.TryParseExact(text.Value, PropertyValue.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
}
