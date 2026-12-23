namespace Sacco.Domain.Common;

/// <summary>An entity that belongs to one SACCO (tenant). Filtered by EF and protected by RLS (docs/04 §4.1).</summary>
public interface ITenantOwned
{
    /// <summary>The owning tenant; stamped from the tenant context on insert, never taken from input.</summary>
    Guid TenantId { get; }
}
