namespace Sacco.Domain.Common.Money;

/// <summary>
/// The only place money is rounded (docs/03 §1). Always passes <see cref="MidpointRounding"/> explicitly,
/// because C#'s default is banker's rounding while PostgreSQL rounds ties away from zero.
/// </summary>
public static class MoneyRounding
{
    /// <summary>Rounds <paramref name="value"/> to <paramref name="decimals"/> places with the tenant's mode.</summary>
    public static decimal Round(decimal value, RoundingMode mode, int decimals = 2) =>
        Math.Round(value, decimals, ToMidpoint(mode));

    /// <summary>True when the value has no significant digits beyond <paramref name="decimals"/> (trailing zeros don't count).</summary>
    public static bool HasAtMostDecimals(decimal value, int decimals) =>
        value == Math.Round(value, decimals, MidpointRounding.ToZero);

    /// <summary>Throws when the value has more than <paramref name="decimals"/> significant decimals; the posting engine never lets a column decide a cent.</summary>
    public static void EnsureScale(decimal value, int decimals = 2)
    {
        if (!HasAtMostDecimals(value, decimals))
        {
            throw new ArgumentException($"Amount {value} has more than {decimals} decimals.", nameof(value));
        }
    }

    private static MidpointRounding ToMidpoint(RoundingMode mode) => mode switch
    {
        RoundingMode.HalfUp => MidpointRounding.AwayFromZero,
        RoundingMode.HalfEven => MidpointRounding.ToEven,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown rounding mode."),
    };
}
