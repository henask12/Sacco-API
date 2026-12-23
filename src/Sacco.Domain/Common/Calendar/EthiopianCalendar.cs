namespace Sacco.Domain.Common.Calendar;

/// <summary>
/// Ethiopian ↔ Gregorian conversion by Julian day number, in integers only. Checked against the fixture
/// shared with Sacco-UI (tests/fixtures/ethiopian-calendar.json). Dates are stored Gregorian; Ethiopian is
/// for display, input and schedules (CLAUDE.md rule 11).
/// </summary>
public static class EthiopianCalendar
{
    // Julian day number offset of the Amete Mihret era (Dershowitz–Reingold).
    private const int Era = 1723856;

    // DateOnly.DayNumber counts from 0001-01-01 (proleptic Gregorian), whose JDN is 1721426.
    private const int DayNumberToJdn = 1721426;

    /// <summary>Ethiopian year Y is a leap year (Pagume has 6 days) when Y % 4 == 3.</summary>
    public static bool IsLeapYear(int year) => Mod(year, 4) == 3;

    /// <summary>30 for months 1–12; 5 or 6 for Pagume.</summary>
    public static int DaysInMonth(int year, int month)
    {
        if (month is < 1 or > 13)
        {
            throw new ArgumentOutOfRangeException(nameof(month), month, "Month must be 1–13.");
        }

        return month < 13 ? 30 : IsLeapYear(year) ? 6 : 5;
    }

    /// <summary>True when the month and day exist in that year.</summary>
    public static bool IsValid(EthiopianDate date) =>
        date.Month is >= 1 and <= 13 && date.Day >= 1 && date.Day <= DaysInMonth(date.Year, date.Month);

    /// <summary>The Ethiopian date of a Gregorian date.</summary>
    public static EthiopianDate ToEthiopian(DateOnly date)
    {
        var jdn = date.DayNumber + DayNumberToJdn;
        var r = Mod(jdn - Era, 1461);
        var n = Mod(r, 365) + (365 * Quotient(r, 1460));
        var year = (4 * Quotient(jdn - Era, 1461)) + Quotient(r, 365) - Quotient(r, 1460);
        return new EthiopianDate(year, Quotient(n, 30) + 1, Mod(n, 30) + 1);
    }

    /// <summary>The Gregorian date of an Ethiopian date; throws for a date that doesn't exist (e.g. Pagume 6 in a common year).</summary>
    public static DateOnly ToGregorian(EthiopianDate date)
    {
        if (!IsValid(date))
        {
            throw new ArgumentOutOfRangeException(nameof(date), date, "Not a valid Ethiopian date.");
        }

        var jdn = Era + 365 + (365 * (date.Year - 1)) + Quotient(date.Year, 4) + (30 * date.Month) + date.Day - 31;
        return DateOnly.FromDayNumber(jdn - DayNumberToJdn);
    }

    private static int Quotient(int a, int b) => (int)Math.Floor((decimal)a / b);

    private static int Mod(int a, int b) => a - (b * Quotient(a, b));
}
