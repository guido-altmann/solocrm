using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SoloCrm.Domain.CustomProperties;

/// <summary>
/// The key of a custom property: its address in the jsonb column and the REST API (SPEC 2.7). ASCII letters and
/// digits, starting with a letter, at most <see cref="MaxLength"/> characters; fixed once the property exists.
/// </summary>
public static partial class PropertyKey
{
    public const int MaxLength = 50;

    /// <summary>Used when a label has no letters or digits, and as prefix when it starts with a digit.</summary>
    private const string Fallback = "field";

    public static bool IsValid(string? key) => key is not null && KeyPattern().IsMatch(key);

    /// <summary>
    /// Derives a key from a label in camelCase: German umlauts and ß are transcribed, other accents dropped, everything
    /// but ASCII letters and digits separates words („Größe (MA)“ → <c>groesseMa</c>). A key taken regardless of case
    /// gets the suffix 2, 3 …
    /// </summary>
    public static string FromLabel(string label, IEnumerable<string> takenKeys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(takenKeys);

        var words = WordPattern().Matches(ToAscii(label)).Select(m => m.Value).ToList();
        var key = string.Concat(words.Select((word, index) => index == 0
            ? word.ToLowerInvariant()
            : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()));
        if (key.Length == 0)
        {
            key = Fallback;
        }
        else if (char.IsAsciiDigit(key[0]))
        {
            key = Fallback + key;
        }

        var taken = takenKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidate = Truncate(key, MaxLength);
        for (var suffix = 2; taken.Contains(candidate); suffix++)
        {
            var text = suffix.ToString(CultureInfo.InvariantCulture);
            candidate = Truncate(key, MaxLength - text.Length) + text;
        }

        return candidate;
    }

    private static string ToAscii(string label)
    {
        var transcribed = label
            .Replace("Ä", "Ae", StringComparison.Ordinal).Replace("Ö", "Oe", StringComparison.Ordinal)
            .Replace("Ü", "Ue", StringComparison.Ordinal).Replace("ä", "ae", StringComparison.Ordinal)
            .Replace("ö", "oe", StringComparison.Ordinal).Replace("ü", "ue", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal);

        var builder = new StringBuilder(transcribed.Length);
        foreach (var c in transcribed.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9]{0,49}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("[a-zA-Z0-9]+")]
    private static partial Regex WordPattern();
}
