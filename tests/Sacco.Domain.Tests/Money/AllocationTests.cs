using Sacco.Domain.Common.Money;

namespace Sacco.Domain.Tests.Money;

/// <summary>Same cases as Sacco-UI packages/lib money "allocate (largest remainder)".</summary>
public class AllocationTests
{
    [Fact]
    public void largest_remainder_matches_the_typescript_cases()
    {
        Allocation.LargestRemainder(100.00m, [1m, 1m, 1m]).ShouldBe([33.34m, 33.33m, 33.33m]);
        Allocation.LargestRemainder(90000.00m, [45000m, 45000m]).ShouldBe([45000.00m, 45000.00m]);
        Allocation.LargestRemainder(10.00m, [30000m, 45000m, 45000m]).ShouldBe([2.50m, 3.75m, 3.75m]);
        Allocation.LargestRemainder(0.05m, [1m, 1m]).ShouldBe([0.03m, 0.02m]);
        foreach (var (total, weights) in new (decimal, decimal[])[] { (100.00m, [1m, 1m, 1m]), (1000.00m, [3m, 3m, 3m, 1m]), (0.05m, [1m, 1m]), (10.00m, [30000m, 45000m, 45000m]) })
        {
            Allocation.LargestRemainder(total, weights).Sum().ShouldBe(total);
        }
    }

    [Fact]
    public void largest_remainder_rejects_bad_input()
    {
        Should.Throw<ArgumentException>(() => Allocation.LargestRemainder(-1.00m, [1m]));
        Should.Throw<ArgumentException>(() => Allocation.LargestRemainder(1.00m, []));
        Should.Throw<ArgumentException>(() => Allocation.LargestRemainder(1.00m, [1m, -1m]));
        Should.Throw<ArgumentException>(() => Allocation.LargestRemainder(1.00m, [0m, 0m]));
        Should.Throw<ArgumentException>(() => Allocation.LargestRemainder(1.001m, [1m]));
    }
}
