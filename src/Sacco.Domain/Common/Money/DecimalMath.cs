namespace Sacco.Domain.Common.Money;

/// <summary>Decimal helpers; C# has no Math.Pow for decimal and money never goes through double (docs/03 §1).</summary>
public static class DecimalMath
{
    /// <summary><paramref name="value"/> to a non-negative integer power, by repeated multiplication.</summary>
    public static decimal Power(decimal value, int exponent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(exponent);
        var result = 1m;
        for (var i = 0; i < exponent; i++)
        {
            result *= value;
        }

        return result;
    }
}
