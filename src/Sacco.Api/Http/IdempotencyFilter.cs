using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Net.Http.Headers;
using Sacco.Application.Common;
using Sacco.Application.Common.Errors;

namespace Sacco.Api.Http;

/// <summary>
/// Idempotency-Key for creating requests (docs/13 §8). Runs on the staff and member surfaces inside the request
/// transaction, and is switched on per endpoint with <see cref="IdempotencyEndpoints.RequireIdempotency{TBuilder}"/>.
/// The claim, the work and the answer commit together: a crash, a failed commit or a 5xx leaves the key free and nothing
/// done. A refusal (any 4xx, thrown or returned) undoes its work but keeps its answer. A repeat from the same caller with
/// the same method, target and body gets the first answer with <c>Idempotency-Replayed: true</c>; one that arrives while
/// the first is running waits up to 2 seconds for it, then gets 409 IDEMPOTENCY_IN_PROGRESS.
/// </summary>
public sealed partial class IdempotencyFilter : IEndpointFilter
{
    /// <summary>The request header.</summary>
    public const string HeaderName = "Idempotency-Key";

    /// <summary>Set on replayed answers.</summary>
    public const string ReplayedHeader = "Idempotency-Replayed";

    internal const string HandledItem = "Sacco.Idempotency.Handled";

    private static readonly string[] ReplayedHeaders = [HeaderNames.Location, HeaderNames.ETag];

    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        if (http.GetEndpoint()?.Metadata.GetMetadata<IdempotentEndpoint>() is null)
        {
            return await next(context).ConfigureAwait(false);
        }

        http.Items[HandledItem] = true;
        var keys = http.Request.Headers[HeaderName];
        if (keys.Count != 1 || !UsableKey().IsMatch(keys[0] ?? string.Empty))
        {
            throw new AppException("IDEMPOTENCY_KEY_REQUIRED", "Send one Idempotency-Key header of 1 to 100 visible characters", StatusCodes.Status400BadRequest);
        }

        var key = keys[0]!;
        var store = http.RequestServices.GetRequiredService<IIdempotencyStore>();
        var request = new IdempotencyRequest(
            key,
            CallerIdentity.SubjectOf(http.User) ?? string.Empty,
            http.Request.Method,
            http.Request.Path.Value + http.Request.QueryString.Value,
            await HashBodyAsync(http.Request, http.RequestAborted).ConfigureAwait(false));
        var claim = await store.ClaimAsync(request, http.RequestAborted).ConfigureAwait(false);
        switch (claim.Outcome)
        {
            case IdempotencyOutcome.Reused:
                throw new AppException("IDEMPOTENCY_KEY_REUSED", "This Idempotency-Key was already used for a different request", StatusCodes.Status422UnprocessableEntity);
            case IdempotencyOutcome.InProgress:
                throw new AppException("IDEMPOTENCY_IN_PROGRESS", "A request with this Idempotency-Key is still running; retry shortly", StatusCodes.Status409Conflict);
            case IdempotencyOutcome.Completed:
                return new StoredResult(claim.Response!, replayed: true, commit: false);
        }

        // An unexpected exception leaves here: the request transaction rolls back the claim and the work together.
        var answer = await RunAndRenderAsync(context, next).ConfigureAwait(false);
        if (answer.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            return new StoredResult(answer, replayed: false, commit: false);
        }

        // Not cancellable from here: the answer is kept with the work, even when the client has gone.
        if (answer.StatusCode >= StatusCodes.Status400BadRequest)
        {
            await store.DiscardWorkAsync(CancellationToken.None).ConfigureAwait(false);
        }

        await store.SaveAnswerAsync(key, answer, CancellationToken.None).ConfigureAwait(false);
        return new StoredResult(answer, replayed: false, commit: true);
    }

    // Runs the handler and renders its answer into a buffer, ignoring client cancellation so the stored answer is complete.
    // A thrown refusal (AppException below 500) is rendered exactly as the exception handler would.
    private static async Task<StoredResponse> RunAndRenderAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var original = http.Response.Body;
        var aborted = http.RequestAborted;
        using var buffer = new MemoryStream();
        http.Response.Body = buffer;
        try
        {
            object? result;
            try
            {
                result = await next(context).ConfigureAwait(false);
            }
            catch (AppException refusal) when (refusal.Status < StatusCodes.Status500InternalServerError)
            {
                http.RequestAborted = CancellationToken.None;
                foreach (var handler in http.RequestServices.GetServices<IExceptionHandler>())
                {
                    if (await handler.TryHandleAsync(http, refusal, CancellationToken.None).ConfigureAwait(false))
                    {
                        break;
                    }
                }

                return Capture(http, buffer);
            }

            http.RequestAborted = CancellationToken.None;
            await AsResult(result).ExecuteAsync(http).ConfigureAwait(false);
            return Capture(http, buffer);
        }
        finally
        {
            http.Response.Body = original;
            http.RequestAborted = aborted;
        }
    }

    private static StoredResponse Capture(HttpContext http, MemoryStream buffer)
    {
        var headers = ReplayedHeaders
            .Where(name => http.Response.Headers.ContainsKey(name))
            .ToDictionary(name => name, name => http.Response.Headers[name].ToString(), StringComparer.OrdinalIgnoreCase);
        return new StoredResponse(http.Response.StatusCode, http.Response.ContentType, headers, Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    // What minimal APIs would do with a handler's return value.
    private static IResult AsResult(object? value) => value switch
    {
        IResult result => result,
        string text => TypedResults.Text(text),
        _ => TypedResults.Json(value),
    };

    private static async Task<string> HashBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.Body.CanSeek)
        {
            throw new InvalidOperationException("Request buffering is off for this idempotent endpoint; call UseIdempotencyBuffering() after UseRouting().");
        }

        request.Body.Position = 0;
        var hash = await SHA256.HashDataAsync(request.Body, cancellationToken).ConfigureAwait(false);
        request.Body.Position = 0;
        return Convert.ToHexStringLower(hash);
    }

    [GeneratedRegex(@"^[\x21-\x7E]{1,100}$")]
    private static partial Regex UsableKey();

    private sealed class StoredResult(StoredResponse response, bool replayed, bool commit) : IResult, ITransactionOutcome
    {
        public bool Commit => commit;

        public async Task ExecuteAsync(HttpContext httpContext)
        {
            var http = httpContext.Response;
            http.StatusCode = response.StatusCode;
            if (response.ContentType is { Length: > 0 } contentType)
            {
                http.ContentType = contentType;
            }

            foreach (var (name, value) in response.Headers)
            {
                http.Headers[name] = value;
            }

            if (replayed)
            {
                http.Headers[ReplayedHeader] = "true";
            }

            if (response.Body.Length > 0)
            {
                var bytes = Encoding.UTF8.GetBytes(response.Body);
                http.ContentLength = bytes.Length;
                await http.Body.WriteAsync(bytes, httpContext.RequestAborted).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>A filter's verdict on the request transaction: commit or roll back.</summary>
internal interface ITransactionOutcome
{
    bool Commit { get; }
}

/// <summary>Endpoint metadata: this endpoint requires an Idempotency-Key.</summary>
public sealed class IdempotentEndpoint
{
    /// <summary>The single instance.</summary>
    public static readonly IdempotentEndpoint Instance = new();

    private IdempotentEndpoint()
    {
    }
}

/// <summary>Opting endpoints in, and the request buffering the body hash needs.</summary>
public static class IdempotencyEndpoints
{
    /// <summary>
    /// Requires an Idempotency-Key on this endpoint. Staff and member surfaces only: elsewhere the endpoint fails loudly
    /// rather than silently running without the guarantee.
    /// </summary>
    public static TBuilder RequireIdempotency<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(IdempotentEndpoint.Instance);
        builder.AddEndpointFilter(static (context, next) => context.HttpContext.Items.ContainsKey(IdempotencyFilter.HandledItem)
            ? next(context)
            : throw new InvalidOperationException("RequireIdempotency() works only on the staff and member surfaces."));
        return builder;
    }

    /// <summary>Buffers request bodies of idempotent endpoints so the filter can hash them after model binding. After UseRouting().</summary>
    public static IApplicationBuilder UseIdempotencyBuffering(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<IdempotentEndpoint>() is not null)
            {
                context.Request.EnableBuffering();
            }

            return next(context);
        });
}
