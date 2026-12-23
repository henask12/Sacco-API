using Sacco.Domain.Common.Money;

namespace Sacco.Domain.Tests.Money;

public class MoneyRoundingTests
{
    [Fact]
    public void half_up_rounds_ties_away_from_zero()
    {
        MoneyRounding.Round(0.125m, RoundingMode.HalfUp).ShouldBe(0.13m);
        MoneyRounding.Round(-0.125m, RoundingMode.HalfUp).ShouldBe(-0.13m);
        MoneyRounding.Round(2.5m, RoundingMode.HalfUp, 0).ShouldBe(3m);
    }

    [Fact]
    public void half_even_rounds_ties_to_even()
    {
        MoneyRounding.Round(0.125m, RoundingMode.HalfEven).ShouldBe(0.12m);
        MoneyRounding.Round(0.135m, RoundingMode.HalfEven).ShouldBe(0.14m);
        MoneyRounding.Round(2.5m, RoundingMode.HalfEven, 0).ShouldBe(2m);
    }

    [Fact]
    public void ensure_scale_rejects_more_than_two_decimals()
    {
        Should.Throw<ArgumentException>(() => MoneyRounding.EnsureScale(1.255m));
        Should.NotThrow(() => MoneyRounding.EnsureScale(1.2500m));
        MoneyRounding.HasAtMostDecimals(1.2500m, 2).ShouldBeTrue();
        MoneyRounding.HasAtMostDecimals(-0.001m, 2).ShouldBeFalse();
    }
}
