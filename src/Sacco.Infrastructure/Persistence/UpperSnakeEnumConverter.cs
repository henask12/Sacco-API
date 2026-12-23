using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Sacco.Infrastructure.Persistence;

/// <summary>Stores enums as upper-case snake text (PendingApproval → PENDING_APPROVAL), the API's codes (docs/13).</summary>
public sealed class UpperSnakeEnumConverter<TEnum>() : ValueConverter<TEnum, string>(v => EnumCodes.ToCode(v), s => EnumCodes.FromCode<TEnum>(s))
    where TEnum : struct, Enum;

/// <summary>Enum ↔ upper-case snake code.</summary>
public static class EnumCodes
{
    /// <summary>PendingApproval → PENDING_APPROVAL.</summary>
    public static string ToCode<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = value.ToString();
        var code = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
            {
                code.Append('_');
            }

            code.Append(char.ToUpperInvariant(name[i]));
        }

        return code.ToString();
    }

    /// <summary>PENDING_APPROVAL → PendingApproval.</summary>
    public static TEnum FromCode<TEnum>(string code)
        where TEnum : struct, Enum =>
        Enum.Parse<TEnum>(code.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true);
}
