using Sacco.Domain.Common.Calendar;

namespace Sacco.Domain.Tests.Calendar;

public class IsoDateTests
{
    [Fact]
    public void iso_date_accepts_only_yyyy_mm_dd()
    {
        IsoDate.Parse("2026-12-23").ShouldBe(new DateOnly(2026, 12, 23));
        IsoDate.TryParse("2026-1-2", out _).ShouldBeFalse();
        IsoDate.TryParse("23/12/2026", out _).ShouldBeFalse();
        IsoDate.TryParse("2026-12-23T00:00", out _).ShouldBeFalse();
        IsoDate.TryParse(null, out _).ShouldBeFalse();
        IsoDate.TryParse("2026-02-30", out _).ShouldBeFalse();
        Should.Throw<FormatException>(() => IsoDate.Parse("2026/12/23"));
        IsoDate.Format(new DateOnly(2027, 1, 7)).ShouldBe("2027-01-07");
    }
}
