using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacco.Api.Json;

/// <summary>
/// Money and rates travel as JSON strings ("1250.00"), never numbers, so no client ever rounds them through a float
/// (docs/13 §5). Reads only a plain decimal string — optional minus, digits, optional point and digits; no exponent,
/// spaces, plus sign or separators — with at most 28 significant digits, so nothing is silently rounded. Writes the
/// invariant form with its scale kept and no exponent. Handles values split across buffer segments.
/// </summary>
public sealed class DecimalStringConverter : JsonConverter<decimal>
{
    /// <summary>The message clients see in <c>errors</c> for a malformed amount.</summary>
    public const string FormatMessage = "Must be a decimal string such as \"1250.00\"";

    private const int MaxLength = 64;
    private const int MaxSignificantDigits = 28;

    /// <inheritdoc />
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new DecimalFormatException();
        }

        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length is 0 or > MaxLength)
        {
            throw new DecimalFormatException();
        }

        Span<byte> buffer = stackalloc byte[MaxLength];
        var text = reader.HasValueSequence || reader.ValueIsEscaped ? buffer[..reader.CopyString(buffer)] : reader.ValueSpan;
        if (!IsPlainDecimal(text)
            || !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            throw new DecimalFormatException();
        }

        return value;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Span<byte> buffer = stackalloc byte[MaxLength];
        if (!value.TryFormat(buffer, out var written, default, CultureInfo.InvariantCulture))
        {
            throw new InvalidOperationException("A decimal did not fit the output buffer.");
        }

        writer.WriteStringValue(buffer[..written]);
    }

    private static bool IsPlainDecimal(ReadOnlySpan<byte> text)
    {
        var i = text.Length > 0 && text[0] == (byte)'-' ? 1 : 0;
        var significant = 0;
        var integerDigits = 0;
        for (; i < text.Length && IsDigit(text[i]); i++, integerDigits++)
        {
            if (significant > 0 || text[i] != (byte)'0')
            {
                significant++;
            }
        }

        if (integerDigits == 0)
        {
            return false;
        }

        if (i < text.Length)
        {
            if (text[i] != (byte)'.')
            {
                return false;
            }

            var fractionDigits = 0;
            for (i++; i < text.Length && IsDigit(text[i]); i++, fractionDigits++)
            {
                significant++;
            }

            if (fractionDigits == 0 || i < text.Length)
            {
                return false;
            }
        }

        return significant <= MaxSignificantDigits;
    }

    private static bool IsDigit(byte b) => b is >= (byte)'0' and <= (byte)'9';
}

/// <summary>Thrown for a malformed amount; the API reports it as a field error with <see cref="DecimalStringConverter.FormatMessage"/>.</summary>
internal sealed class DecimalFormatException : JsonException
{
    public DecimalFormatException()
        : base(DecimalStringConverter.FormatMessage)
    {
    }

    public DecimalFormatException(string message)
        : base(message)
    {
    }

    public DecimalFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
