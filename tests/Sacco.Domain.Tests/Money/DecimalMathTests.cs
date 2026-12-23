using Sacco.Domain.Common.Money;

namespace Sacco.Domain.Tests.Money;

public class DecimalMathTests
{
    [Fact]
    public void power_multiplies_exactly()
    {
        DecimalMath.Power(1.01m, 12).ShouldBe(1.126825030131969720661201m);
        DecimalMath.Power(5m, 0).ShouldBe(1m);
        Should.Throw<ArgumentOutOfRangeException>(() => DecimalMath.Power(2m, -1));
    }
}
