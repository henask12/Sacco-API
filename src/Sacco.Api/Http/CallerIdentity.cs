using System.Security.Claims;

namespace Sacco.Api.Http;

/// <summary>Who is calling, from the token only.</summary>
public static class CallerIdentity
{
    /// <summary>The token subject (<c>sub</c>, or the mapped name identifier), or null for anonymous callers.</summary>
    public static string? SubjectOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var subject = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return subject is { Length: > 0 } ? subject : null;
    }
}
