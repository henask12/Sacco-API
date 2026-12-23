using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Sacco.Api.Hosting;

/// <summary>
/// One fixed window per caller: <c>user:&lt;sub&gt;</c> when signed in, else <c>ip:&lt;address&gt;</c> (docs/13 §11).
/// Limits come from RateLimiting:PermitLimit (600) and RateLimiting:WindowSeconds (60). Health checks are exempt.
/// Behind a reverse proxy the forwarded-headers middleware must be configured, or every anonymous caller shares one window.
/// </summary>
public static class RateLimitingSetup
{
    /// <summary>Registers the global limiter; configuration is read when the middleware starts.</summary>
    public static IServiceCollection AddSaccoRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var permitLimit = configuration.GetValue("RateLimiting:PermitLimit", 600);
            var windowSeconds = configuration.GetValue("RateLimiting:WindowSeconds", 60);
            if (permitLimit <= 0 || windowSeconds <= 0)
            {
                throw new InvalidOperationException("RateLimiting:PermitLimit and RateLimiting:WindowSeconds must be positive.");
            }

            var window = new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true,
            };
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
                    ? RateLimitPartition.GetNoLimiter("health")
                    : RateLimitPartition.GetFixedWindowLimiter(PartitionKey(context), _ => window));
            options.OnRejected = OnRejectedAsync;
        });
        return services;
    }

    /// <summary>The caller's window: the token subject, or the remote address for anonymous calls.</summary>
    public static string PartitionKey(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var subject = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst("sub")?.Value ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            : null;
        return subject is { Length: > 0 } ? $"user:{subject}" : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var problem = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests; try again shortly" };
        problem.Extensions["code"] = "RATE_LIMITED";
        await http.RequestServices.GetRequiredService<IProblemDetailsService>()
            .TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem }).ConfigureAwait(false);
    }
}
