namespace Sacco.Domain.Common.Calendar;

/// <summary>A date in the Ethiopian calendar: 12 months of 30 days and Pagume (month 13) of 5 or 6 days.</summary>
/// <param name="Year">Ethiopian year (Amete Mihret).</param>
/// <param name="Month">1–13; 13 is Pagume.</param>
/// <param name="Day">1–30 (1–5, or 1–6 in a leap year, for Pagume).</param>
public readonly record struct EthiopianDate(int Year, int Month, int Day);
