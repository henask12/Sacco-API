using System.Text.RegularExpressions;
using Serilog.Context;

namespace Sacco.Api.Hosting;

/// <summary>
/// Accepts a safe <c>X-Correlation-ID</c> from the caller or makes one, echoes it on the response and puts it on every
/// log event of the request (docs/13 §8, observability). Unsafe values are replaced, never logged as sent.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    /// <summary>The header name, request and response.</summary>
    public const string HeaderName = "X-Correlation-ID";

    /// <summary>Key in <see cref="HttpContext.Items"/>.</summary>
    public const string ItemKey = "CorrelationId";

    /// <summary>Runs the middleware.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sent = context.Request.Headers[HeaderName].ToString();
        var correlationId = SafeId().IsMatch(sent) ? sent : Guid.CreateVersion7().ToString("N");
        context.Items[ItemKey] = correlationId;

        // OnStarting, so the header survives the exception handler clearing the response.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context).ConfigureAwait(false);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex SafeId();
}
