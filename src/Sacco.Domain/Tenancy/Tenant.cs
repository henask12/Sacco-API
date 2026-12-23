namespace Sacco.Domain.Tenancy;

/// <summary>A SACCO on the platform (docs/05 §1, platform table: no tenant_id, no RLS).</summary>
public sealed class Tenant
{
    private Tenant()
    {
    }

    /// <summary>UUIDv7 key.</summary>
    public Guid Id { get; private set; }

    /// <summary>Short unique code, e.g. ATS.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Registered legal name.</summary>
    public string LegalName { get; private set; } = string.Empty;

    /// <summary>Display name in English.</summary>
    public string DisplayNameEn { get; private set; } = string.Empty;

    /// <summary>Display name in Amharic.</summary>
    public string DisplayNameAm { get; private set; } = string.Empty;

    /// <summary>Active, suspended or closed.</summary>
    public TenantStatus Status { get; private set; }

    /// <summary>When the tenant was created (UTC).</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>A new active tenant.</summary>
    public static Tenant Create(string code, string legalName, string displayNameEn, string displayNameAm, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(legalName);
        return new Tenant
        {
            Id = Guid.CreateVersion7(),
            Code = code,
            LegalName = legalName,
            DisplayNameEn = displayNameEn,
            DisplayNameAm = displayNameAm,
            Status = TenantStatus.Active,
            CreatedAt = createdAt,
        };
    }
}

/// <summary>Tenant lifecycle, stored as ACTIVE, SUSPENDED, CLOSED.</summary>
public enum TenantStatus
{
    /// <summary>Operating.</summary>
    Active,

    /// <summary>Temporarily blocked; staff get 403 TEN_SUSPENDED.</summary>
    Suspended,

    /// <summary>No longer operating.</summary>
    Closed,
}
