using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Sacco.Application.Common.Errors;

namespace Sacco.Api.Hosting;

/// <summary>
/// Turns exceptions into ProblemDetails. Known failures (<see cref="AppException"/>) keep their code and are logged at
/// Information; anything else is a 500 INTERNAL_ERROR with no exception text in the body, logged here once at Error.
/// </summary>
public sealed partial class SaccoExceptionHandler(IProblemDetailsService problemDetails, ILogger<SaccoExceptionHandler> logger) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        ProblemDetails problem;
        switch (exception)
        {
            case RequestValidationException validation:
                problem = new HttpValidationProblemDetails(validation.Errors.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal));
                Fill(problem, validation.Code, validation.Title, validation.Status);
                LogKnown(logger, validation.Code, validation.Status);
                break;
            case AppException known:
                problem = Fill(new ProblemDetails(), known.Code, known.Title, known.Status);
                LogKnown(logger, known.Code, known.Status);
                break;
            case BadHttpRequestException bad:
                problem = Fill(new ProblemDetails(), ProblemDetailsSetup.DefaultCode(bad.StatusCode), "The request could not be read", bad.StatusCode);
                LogKnown(logger, (string)problem.Extensions["code"]!, bad.StatusCode);
                break;
            case OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested:
                // The client went away (common on poor networks): nothing to send, nothing to alarm about.
                LogCancelled(logger);
                httpContext.Response.StatusCode = 499;
                return true;
            default:
                problem = Fill(new ProblemDetails(), "INTERNAL_ERROR", "An unexpected error occurred", StatusCodes.Status500InternalServerError);
                LogUnexpected(logger, exception);
                break;
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem }).ConfigureAwait(false);
        return true;
    }

    private static ProblemDetails Fill(ProblemDetails problem, string code, string title, int status)
    {
        problem.Title = title;
        problem.Status = status;
        problem.Extensions["code"] = code;
        return problem;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request refused with {Code} ({Status})")]
    private static partial void LogKnown(ILogger logger, string code, int status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Request cancelled by the client")]
    private static partial void LogCancelled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception")]
    private static partial void LogUnexpected(ILogger logger, Exception exception);
}
