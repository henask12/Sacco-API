using Sacco.Application.Common;

namespace Sacco.Infrastructure.Persistence;

/// <summary>Scoped tenant context. Set once per request or job, from the token or the job's argument.</summary>
public sealed class TenantContext : ITenantContext
{
    /// <inheritdoc />
    public Guid? TenantId { get; private set; }

    /// <summary>Sets the tenant; setting a different tenant later in the same scope throws.</summary>
    public void Set(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("The tenant id must not be empty.", nameof(tenantId));
        }

        if (TenantId is { } current && current != tenantId)
        {
            throw new TenantMismatchException("The tenant is already set for this scope.");
        }

        TenantId = tenantId;
    }
}
