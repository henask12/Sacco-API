using System.Globalization;
using Microsoft.Net.Http.Headers;
using Sacco.Application.Common.Errors;

namespace Sacco.Api.Http;

/// <summary>Record versions as weak ETags, and the If-Match check every update needs (docs/13 §8, optimistic concurrency).</summary>
public static class ETags
{
    /// <summary>W/"&lt;version&gt;".</summary>
    public static string ForVersion(long version) => $"W/\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    /// <summary>
    /// 428 PRECONDITION_REQUIRED when If-Match is missing, malformed or "*" (an update must name the version it read);
    /// 412 PRECONDITION_FAILED when no listed tag matches <paramref name="currentVersion"/> (weak comparison).
    /// </summary>
    public static void RequireIfMatch(HttpContext http, long currentVersion)
    {
        ArgumentNullException.ThrowIfNull(http);
        var header = http.Request.Headers.IfMatch;
        if (!EntityTagHeaderValue.TryParseList(header, out var tags) || tags.Count == 0 || tags.Any(t => t.Equals(EntityTagHeaderValue.Any)))
        {
            throw new AppException("PRECONDITION_REQUIRED", "Send If-Match with the ETag from your last read", StatusCodes.Status428PreconditionRequired);
        }

        var current = EntityTagHeaderValue.Parse(ForVersion(currentVersion));
        if (!tags.Any(tag => tag.Compare(current, useStrongComparison: false)))
        {
            throw new AppException("PRECONDITION_FAILED", "The record changed since you read it; reload and try again", StatusCodes.Status412PreconditionFailed);
        }
    }

    /// <summary>True when an If-None-Match list holds "*" or a tag equal to <paramref name="etag"/> (weak comparison).</summary>
    public static bool NoneMatchHits(Microsoft.Extensions.Primitives.StringValues ifNoneMatch, string etag)
    {
        if (!EntityTagHeaderValue.TryParseList(ifNoneMatch, out var tags) || tags.Count == 0 || !EntityTagHeaderValue.TryParse(etag, out var ours))
        {
            return false;
        }

        return tags.Any(tag => tag.Equals(EntityTagHeaderValue.Any) || tag.Compare(ours, useStrongComparison: false));
    }
}
