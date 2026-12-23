using System.Diagnostics;

namespace Sacco.Api.Hosting;

/// <summary>RFC 9457 ProblemDetails for every error, always with <c>code</c> and <c>traceId</c> (docs/13 §7).</summary>
public static class ProblemDetailsSetup
{
    /// <summary>Base of the <c>type</c> URI; the code is appended. Placeholder until the error docs site exists (docs/13 §7).</summary>
    public const string ErrorTypeBase = "https://docs.sacco.example/errors/";

    /// <summary>ProblemDetails service, the exception handler, and the defaults for framework-produced errors.</summary>
    public static IServiceCollection AddSaccoProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            var status = problem.Status ?? context.HttpContext.Response.StatusCode;
            if (!problem.Extensions.TryGetValue("code", out var existing) || existing is not string { Length: > 0 })
            {
                problem.Extensions["code"] = DefaultCode(status);
            }

            problem.Type = ErrorTypeBase + problem.Extensions["code"];
            problem.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
        });
        services.AddExceptionHandler<SaccoExceptionHandler>();
        return services;
    }

    /// <summary>Codes for errors the framework produces itself (no route, challenge, forbid, bad request …).</summary>
    public static string DefaultCode(int status) => status switch
    {
        400 => "BAD_REQUEST",
        401 => "AUTH_REQUIRED",
        403 => "FORBIDDEN",
        404 => "NOT_FOUND",
        405 => "METHOD_NOT_ALLOWED",
        406 => "NOT_ACCEPTABLE",
        409 => "CONFLICT",
        412 => "PRECONDITION_FAILED",
        413 => "PAYLOAD_TOO_LARGE",
        415 => "UNSUPPORTED_MEDIA_TYPE",
        428 => "PRECONDITION_REQUIRED",
        429 => "RATE_LIMITED",
        503 => "SERVICE_UNAVAILABLE",
        >= 500 => "INTERNAL_ERROR",
        _ => $"HTTP_{status}",
    };
}
