namespace Sacco.Application.Common;

/// <summary>
/// Keeps the first answer to each Idempotency-Key (docs/13 §8). Everything happens inside the request's transaction:
/// the claim, the work and the answer commit together or not at all, so a crash or a failed commit leaves the key free
/// and nothing half-done. A concurrent request with the same key waits on the claim for up to 2 seconds, then gets
/// 409 IDEMPOTENCY_IN_PROGRESS.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>Claims the key in the current transaction (and marks the point the work starts from), or reports what holds it.</summary>
    Task<IdempotencyClaim> ClaimAsync(IdempotencyRequest request, CancellationToken cancellationToken);

    /// <summary>Undoes everything done since the claim, keeping the claim — for a refusal whose answer is kept.</summary>
    Task DiscardWorkAsync(CancellationToken cancellationToken);

    /// <summary>Stores the answer of the claimed key in the current transaction; it commits with the work.</summary>
    Task SaveAnswerAsync(string key, StoredResponse response, CancellationToken cancellationToken);
}

/// <summary>
/// What identifies a request under a key: the same key must come from the same caller (token subject) with the same
/// method, target (path and query) and body.
/// </summary>
public sealed record IdempotencyRequest(string Key, string Subject, string Method, string Target, string RequestHash);

/// <summary>A stored answer: status, content type, the headers worth replaying (Location, ETag) and the body text.</summary>
public sealed record StoredResponse(int StatusCode, string? ContentType, IReadOnlyDictionary<string, string> Headers, string Body);

/// <summary>Result of <see cref="IIdempotencyStore.ClaimAsync"/>; <see cref="Response"/> is set only when <see cref="IdempotencyOutcome.Completed"/>.</summary>
public sealed record IdempotencyClaim(IdempotencyOutcome Outcome, StoredResponse? Response = null);

/// <summary>Who holds the key.</summary>
public enum IdempotencyOutcome
{
    /// <summary>This request claimed the key: run it.</summary>
    Claimed,

    /// <summary>Another request with this key is still running: 409 IDEMPOTENCY_IN_PROGRESS.</summary>
    InProgress,

    /// <summary>The key was used by another caller or for another method, target or body: 422 IDEMPOTENCY_KEY_REUSED.</summary>
    Reused,

    /// <summary>The same request already has an answer: replay it.</summary>
    Completed,
}
