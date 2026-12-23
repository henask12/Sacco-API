namespace Sacco.Domain.Common.Money;

/// <summary>The tenant's rounding mode for money (docs/03 §1). Stored per tenant in tenant settings.</summary>
public enum RoundingMode
{
    /// <summary>Ties away from zero (<see cref="MidpointRounding.AwayFromZero"/>): 0.125 → 0.13, −0.125 → −0.13. The default.</summary>
    HalfUp,

    /// <summary>Ties to the even neighbour (<see cref="MidpointRounding.ToEven"/>): 0.125 → 0.12.</summary>
    HalfEven,
}
