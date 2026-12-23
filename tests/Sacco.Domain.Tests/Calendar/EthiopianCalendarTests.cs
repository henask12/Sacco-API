using System.Text.Json;
using Sacco.Domain.Common.Calendar;

namespace Sacco.Domain.Tests.Calendar;

public class EthiopianCalendarTests
{
    private sealed record FixtureDate(int Year, int Month, int Day);

    private sealed record FixtureCase(string Gregorian, FixtureDate Ethiopian);

    private sealed record Fixture(IReadOnlyList<FixtureCase> Cases);

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static Fixture LoadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Calendar", "ethiopian-calendar.json");
        return JsonSerializer.Deserialize<Fixture>(File.ReadAllText(path), WebJson)!;
    }

    [Fact]
    public void matches_every_case_in_the_shared_fixture()
    {
        var cases = LoadFixture().Cases;
        cases.Count.ShouldBe(672);
        foreach (var c in cases)
        {
            var gregorian = DateOnly.ParseExact(c.Gregorian, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var ethiopian = new EthiopianDate(c.Ethiopian.Year, c.Ethiopian.Month, c.Ethiopian.Day);
            EthiopianCalendar.ToEthiopian(gregorian).ShouldBe(ethiopian, c.Gregorian);
            EthiopianCalendar.ToGregorian(ethiopian).ShouldBe(gregorian, c.Gregorian);
        }
    }

    [Fact]
    public void pagume_has_six_days_only_in_leap_years()
    {
        EthiopianCalendar.IsLeapYear(2015).ShouldBeTrue();
        EthiopianCalendar.IsLeapYear(2016).ShouldBeFalse();
        EthiopianCalendar.DaysInMonth(2015, 13).ShouldBe(6);
        EthiopianCalendar.DaysInMonth(2016, 13).ShouldBe(5);
        EthiopianCalendar.DaysInMonth(2016, 1).ShouldBe(30);
        EthiopianCalendar.ToGregorian(new EthiopianDate(2015, 13, 6)).ShouldBe(new DateOnly(2023, 9, 11));
        Should.Throw<ArgumentOutOfRangeException>(() => EthiopianCalendar.ToGregorian(new EthiopianDate(2016, 13, 6)));
        Should.Throw<ArgumentOutOfRangeException>(() => EthiopianCalendar.ToGregorian(new EthiopianDate(2016, 14, 1)));
        EthiopianCalendar.IsValid(new EthiopianDate(2016, 0, 1)).ShouldBeFalse();
    }
}
