namespace Sacco.Application.Common;

/// <summary>The current tenant, taken only from the authenticated principal (docs/04 §4.1). Null when there is none.</summary>
public interface ITenantContext
{
    /// <summary>The tenant of this request or job, or null.</summary>
    Guid? TenantId { get; }
}
