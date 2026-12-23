using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.Net.Http.Headers;

namespace Sacco.Api.Http;

/// <summary>
/// For API GETs answering 200 with JSON: sets an ETag (the endpoint's record version when it set one, else a hash of the
/// body) and answers 304 with no body when If-None-Match matches — cheap revalidation on slow links (docs/13 §8).
/// Every API response gets <c>Cache-Control: private, no-cache</c>: browsers may keep it but must revalidate; shared
/// caches never store member data.
/// </summary>
public sealed class ConditionalGetMiddleware(RequestDelegate next)
{
    /// <summary>The Cache-Control value of API responses.</summary>
    public const string CacheControl = "private, no-cache";

    /// <summary>Runs the middleware.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var response = context.Response;
        response.OnStarting(() =>
        {
            if (!response.Headers.ContainsKey(HeaderNames.CacheControl))
            {
                response.Headers.CacheControl = CacheControl;
            }

            return Task.CompletedTask;
        });

        if (!HttpMethods.IsGet(context.Request.Method))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var original = response.Body;
        using var buffer = new MemoryStream();
        response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            response.Body = original;
        }

        if (response.StatusCode == StatusCodes.Status200OK && IsJson(response.ContentType))
        {
            var etag = response.Headers.ETag.ToString();
            if (etag.Length == 0)
            {
                etag = HashETag(buffer);
                response.Headers.ETag = etag;
            }

            if (ETags.NoneMatchHits(context.Request.Headers.IfNoneMatch, etag))
            {
                response.StatusCode = StatusCodes.Status304NotModified;
                response.ContentType = null;
                response.ContentLength = null;
                return;
            }
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(original, context.RequestAborted).ConfigureAwait(false);
    }

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var media)
        && (media.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) || media.Suffix.Equals("json", StringComparison.OrdinalIgnoreCase));

    // W/"<base64url of the first 16 bytes of SHA-256(body)>"
    private static string HashETag(MemoryStream body)
    {
        var hash = SHA256.HashData(body.GetBuffer().AsSpan(0, (int)body.Length));
        return $"W/\"{Base64Url.EncodeToString(hash.AsSpan(0, 16))}\"";
    }
}
