using Sacco.Domain.Common;

namespace Sacco.Domain.Organisation;

/// <summary>A branch office of a SACCO (docs/02 §3, docs/05 §1). Phase 0 keeps only its identity and names.</summary>
public sealed class Branch : ITenantOwned
{
    private Branch()
    {
    }

    /// <summary>UUIDv7 key.</summary>
    public Guid Id { get; private set; }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <summary>Stable code, unique within the tenant.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Name in English.</summary>
    public string NameEn { get; private set; } = string.Empty;

    /// <summary>Name in Amharic.</summary>
    public string NameAm { get; private set; } = string.Empty;

    /// <summary>Lifecycle status.</summary>
    public RecordStatus Status { get; private set; }

    /// <summary>Concurrency version; the ETag is W/"Version". Starts at 1, +1 on every change.</summary>
    public long Version { get; private set; }

    /// <summary>A new branch. The tenant is stamped when it is saved.</summary>
    public static Branch Create(string code, string nameEn, string nameAm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(nameEn);
        ArgumentException.ThrowIfNullOrWhiteSpace(nameAm);
        return new Branch { Id = Guid.CreateVersion7(), Code = code, NameEn = nameEn, NameAm = nameAm, Status = RecordStatus.Active, Version = 1 };
    }

    /// <summary>Changes both names and bumps the version.</summary>
    public void Rename(string nameEn, string nameAm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nameEn);
        ArgumentException.ThrowIfNullOrWhiteSpace(nameAm);
        NameEn = nameEn;
        NameAm = nameAm;
        Version++;
    }
}
