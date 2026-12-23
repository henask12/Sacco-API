using System.Globalization;
using System.Text.RegularExpressions;

namespace Sacco.Domain.Common.Calendar;

/// <summary>ISO dates as the API carries them: exactly <c>yyyy-MM-dd</c>, Gregorian (docs/04 §8).</summary>
public static partial class IsoDate
{
    private const string Pattern = "yyyy-MM-dd";

    /// <summary>Parses <c>yyyy-MM-dd</c>; throws <see cref="FormatException"/> for anything else.</summary>
    public static DateOnly Parse(string value) =>
        TryParse(value, out var date) ? date : throw new FormatException($"'{value}' is not a date in the form yyyy-MM-dd.");

    /// <summary>Parses <c>yyyy-MM-dd</c> only (two-digit month and day, no time, no other separators).</summary>
    public static bool TryParse(string? value, out DateOnly date)
    {
        date = default;
        return value is not null
            && Shape().IsMatch(value)
            && DateOnly.TryParseExact(value, Pattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>Formats as <c>yyyy-MM-dd</c>.</summary>
    public static string Format(DateOnly date) => date.ToString(Pattern, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();
}
