using Sacco.Infrastructure.Persistence;

namespace Sacco.Api.Hosting;

/// <summary>
/// Sets the request's tenant from the authenticated principal's <c>tenant_id</c> claim — and from nothing else:
/// never headers, route, query or body (docs/04 §4.1). A missing, empty, malformed or ambiguous claim leaves no tenant,
/// so tenant endpoints answer 403 TENANT_REQUIRED.
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    /// <summary>The claim type our tokens carry.</summary>
    public const string TenantClaim = "tenant_id";

    /// <summary>Runs the middleware.</summary>
    public Task InvokeAsync(HttpContext context, TenantContext tenant)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(tenant);
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var values = context.User.FindAll(TenantClaim).Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (values.Count == 1 && Guid.TryParse(values[0], out var id) && id != Guid.Empty)
            {
                tenant.Set(id);
            }
        }

        return next(context);
    }
}
