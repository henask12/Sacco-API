namespace Sacco.Domain.Common.Money;

/// <summary>Splits an amount so the parts always add up exactly to the total (docs/03 §1).</summary>
public static class Allocation
{
    /// <summary>
    /// Largest remainder method, as Sacco-UI's <c>allocate</c>: each part is floored to cents, then the remaining
    /// cents go one by one to the parts with the largest remainders (ties: earlier index first).
    /// </summary>
    public static IReadOnlyList<decimal> LargestRemainder(decimal total, IReadOnlyList<decimal> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (total < 0m)
        {
            throw new ArgumentException("Total must not be negative.", nameof(total));
        }

        MoneyRounding.EnsureScale(total);
        if (weights.Count == 0)
        {
            throw new ArgumentException("At least one weight is required.", nameof(weights));
        }

        if (weights.Any(w => w < 0m))
        {
            throw new ArgumentException("Weights must not be negative.", nameof(weights));
        }

        var weightSum = weights.Sum();
        if (weightSum == 0m)
        {
            throw new ArgumentException("Weights must not all be zero.", nameof(weights));
        }

        var totalCents = total * 100m;
        var raw = weights.Select(w => totalCents * w / weightSum).ToArray();
        var cents = raw.Select(decimal.Floor).ToArray();
        var remaining = totalCents - cents.Sum();
        var order = raw
            .Select((x, i) => (Index: i, Remainder: x - decimal.Floor(x)))
            .OrderByDescending(p => p.Remainder)
            .ThenBy(p => p.Index);
        foreach (var (index, _) in order)
        {
            if (remaining <= 0m)
            {
                break;
            }

            cents[index] += 1m;
            remaining -= 1m;
        }

        return cents.Select(c => c / 100m).ToArray();
    }
}
