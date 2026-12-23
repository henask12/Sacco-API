namespace Sacco.Application.Common;

/// <summary>
/// Keeps the first answer to each Idempotency-Key, per tenant (docs/13 §8). Each call runs in its own short transaction,
/// outside the request's business transaction, so the answer is stored only after the work it describes has committed.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>Claims the key, or reports what already holds it.</summary>
    Task<IdempotencyClaim> BeginAsync(IdempotencyRequest request, CancellationToken cancellationToken);

    /// <summary>Stores the answer of a claimed key (any status below 500).</summary>
    Task CompleteAsync(string key, StoredResponse response, CancellationToken cancellationToken);

    /// <summary>Releases a claimed key that has no answer (5xx or a crash), so a retry can run.</summary>
    Task AbandonAsync(string key, CancellationToken cancellationToken);
}

/// <summary>What identifies a request under a key: the same key must come with the same method, path and body.</summary>
public sealed record IdempotencyRequest(string Key, string Method, string Path, string RequestHash);

/// <summary>A stored answer: status, content type, the headers worth replaying (Location, ETag) and the body text.</summary>
public sealed record StoredResponse(int StatusCode, string? ContentType, IReadOnlyDictionary<string, string> Headers, string Body);

/// <summary>Result of <see cref="IIdempotencyStore.BeginAsync"/>; <see cref="Response"/> is set only when <see cref="IdempotencyOutcome.Completed"/>.</summary>
public sealed record IdempotencyClaim(IdempotencyOutcome Outcome, StoredResponse? Response = null);

/// <summary>Who holds the key.</summary>
public enum IdempotencyOutcome
{
    /// <summary>This request claimed the key: run it.</summary>
    Started,

    /// <summary>Another request with this key has not finished: 409 IDEMPOTENCY_IN_PROGRESS.</summary>
    InProgress,

    /// <summary>The key was used for a different method, path or body: 422 IDEMPOTENCY_KEY_REUSED.</summary>
    Reused,

    /// <summary>The same request already has an answer: replay it.</summary>
    Completed,
}
