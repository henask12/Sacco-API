using Sacco.Api.Http;
using Sacco.Application.Common;

namespace Sacco.Api.Endpoints;

/// <summary>The three API surfaces (docs/13 §2). Staff and member need a principal and a tenant; platform needs a principal.</summary>
public static class Surfaces
{
    /// <summary>OpenAPI group of the staff surface.</summary>
    public const string Staff = "staff";

    /// <summary>OpenAPI group of the member surface.</summary>
    public const string Member = "member";

    /// <summary>OpenAPI group of the platform surface.</summary>
    public const string Platform = "platform";

    /// <summary>Staff endpoints under /api/v1: authenticated, tenant required, one transaction per request.</summary>
    public static RouteGroupBuilder MapStaff(this IEndpointRouteBuilder app) => TenantGroup(app.MapGroup("/api/v1").WithGroupName(Staff));

    /// <summary>Member endpoints under /api/v1/me: authenticated, tenant required, one transaction per request.</summary>
    public static RouteGroupBuilder MapMember(this IEndpointRouteBuilder app) => TenantGroup(app.MapGroup("/api/v1/me").WithGroupName(Member));

    /// <summary>Platform endpoints under /api/v1/platform: authenticated; no tenant (platform roles arrive in Phase 1A).</summary>
    public static RouteGroupBuilder MapPlatform(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/platform").WithGroupName(Platform);
        group.RequireAuthorization();
        return group;
    }

    /// <summary>Creates the three groups and maps every registered <see cref="IEndpointModule"/> into them.</summary>
    public static WebApplication MapSurfaces(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var staff = app.MapStaff();
        var member = app.MapMember();
        var platform = app.MapPlatform();
        foreach (var module in app.Services.GetServices<IEndpointModule>())
        {
            module.Map(staff, member, platform);
            module.MapUngrouped(app);
        }

        return app;
    }

    private static RouteGroupBuilder TenantGroup(RouteGroupBuilder group)
    {
        group.RequireAuthorization();
        group.AddEndpointFilter<RequireTenantFilter>();
        group.AddEndpointFilter<TransactionPerRequestFilter>();
        group.AddEndpointFilter<IdempotencyFilter>(); // inside the transaction: claim, work and answer commit together
        return group;
    }
}

/// <summary>403 TENANT_REQUIRED when the principal carries no usable tenant. Runs before the transaction opens.</summary>
internal sealed class RequireTenantFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // Filters are created once per endpoint, so scoped services come from the request, never the constructor.
        var tenant = context.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
        if (tenant.TenantId is null)
        {
            return ValueTask.FromResult<object?>(Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "A SACCO must be selected for this request",
                extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = "TENANT_REQUIRED" }));
        }

        return next(context);
    }
}

/// <summary>
/// Runs the handler inside one unit of work (docs/04 §4.1: every request, reads included). Commits when the handler
/// returns a success; rolls back on any exception and on a returned error (status 400 or above), so a refusal never keeps
/// its changes. The idempotency filter decides for its own answers. Handlers must materialize their results — a lazy
/// query would run after commit and see nothing (fail-safe).
/// </summary>
internal sealed class TransactionPerRequestFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var unitOfWork = context.HttpContext.RequestServices.GetRequiredService<IUnitOfWork>();
        return await unitOfWork.ExecuteAsync(
            async _ => await next(context).ConfigureAwait(false),
            ShouldCommit,
            context.HttpContext.RequestAborted).ConfigureAwait(false);
    }

    internal static bool ShouldCommit(object? result) => result switch
    {
        ITransactionOutcome outcome => outcome.Commit,
        IStatusCodeHttpResult { StatusCode: >= StatusCodes.Status400BadRequest } => false,
        _ => true,
    };
}
