using Sacco.Domain.Common;

namespace Sacco.Infrastructure.Idempotency;

/// <summary>One Idempotency-Key of one tenant and, once finished, its answer. Purged after 24 hours (job: later phase).</summary>
public sealed class IdempotencyRecord : ITenantOwned
{
    private IdempotencyRecord()
    {
    }

    /// <summary>UUIDv7 key.</summary>
    public Guid Id { get; private set; }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <summary>The client's Idempotency-Key, unique per tenant.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Token subject of the caller who claimed the key; another caller can never replay its answer.</summary>
    public string Subject { get; private set; } = string.Empty;

    /// <summary>HTTP method of the first request.</summary>
    public string Method { get; private set; } = string.Empty;

    /// <summary>Path and query of the first request.</summary>
    public string Target { get; private set; } = string.Empty;

    /// <summary>SHA-256 (hex) of the first request's body.</summary>
    public string RequestHash { get; private set; } = string.Empty;

    /// <summary>Status of the stored answer; null only inside the claiming transaction.</summary>
    public int? StatusCode { get; private set; }

    /// <summary>Content type of the stored answer.</summary>
    public string? ContentType { get; private set; }

    /// <summary>Replayed headers (Location, ETag) as a JSON object.</summary>
    public string? ResponseHeaders { get; private set; }

    /// <summary>Body of the stored answer.</summary>
    public string? ResponseBody { get; private set; }

    /// <summary>When the key was claimed (UTC).</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the answer was stored (UTC); null while in progress.</summary>
    public DateTimeOffset? CompletedAt { get; private set; }
}
