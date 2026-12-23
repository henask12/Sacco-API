using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Sacco.Application.Common;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Infrastructure.Idempotency;

/// <summary>
/// <see cref="IIdempotencyStore"/> on SaccoDbContext, inside the request transaction. The claim is an
/// INSERT … ON CONFLICT DO NOTHING: a concurrent duplicate blocks on the unique index until the first request commits
/// (then replays its answer) or rolls back (then runs), or gives up after 2 seconds.
/// The answer is written with a set-based update, so whatever the handler left in the change tracker is never saved.
/// </summary>
public sealed class IdempotencyStore(SaccoDbContext context, ITenantContext tenant, TimeProvider clock) : IIdempotencyStore
{
    private const string WorkSavepoint = "sacco_idempotent_work";

    // SET takes no parameters, so the wait is a literal: 2 seconds.
    private const string WaitForClaim = "SET LOCAL lock_timeout = '2s'";

    /// <inheritdoc />
    public async Task<IdempotencyClaim> ClaimAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var transaction = CurrentTransaction();
        var tenantId = tenant.TenantId ?? throw new TenantMismatchException("No tenant in context");

        await context.Database.ExecuteSqlRawAsync(WaitForClaim, cancellationToken).ConfigureAwait(false);
        int inserted;
        try
        {
            inserted = await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO sacco.idempotency_records (id, tenant_id, key, subject, method, target, request_hash, created_at)
                VALUES ({Guid.CreateVersion7()}, {tenantId}, {request.Key}, {request.Subject}, {request.Method}, {request.Target}, {request.RequestHash}, {clock.GetUtcNow()})
                ON CONFLICT (tenant_id, key) DO NOTHING
                """,
                cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            // The request holding the key is still running; this transaction is aborted and will be rolled back.
            return new IdempotencyClaim(IdempotencyOutcome.InProgress);
        }

        await context.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout TO DEFAULT", cancellationToken).ConfigureAwait(false);
        if (inserted == 1)
        {
            await transaction.CreateSavepointAsync(WorkSavepoint, cancellationToken).ConfigureAwait(false);
            return new IdempotencyClaim(IdempotencyOutcome.Claimed);
        }

        var existing = await context.Set<IdempotencyRecord>().AsNoTracking()
            .SingleOrDefaultAsync(r => r.Key == request.Key, cancellationToken).ConfigureAwait(false);
        if (existing is null || existing.StatusCode is not { } status)
        {
            return new IdempotencyClaim(IdempotencyOutcome.InProgress);
        }

        if (existing.Subject != request.Subject || existing.Method != request.Method || existing.Target != request.Target || existing.RequestHash != request.RequestHash)
        {
            return new IdempotencyClaim(IdempotencyOutcome.Reused);
        }

        var headers = existing.ResponseHeaders is { } json
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []
            : [];
        return new IdempotencyClaim(
            IdempotencyOutcome.Completed,
            new StoredResponse(status, existing.ContentType, headers, existing.ResponseBody ?? string.Empty));
    }

    /// <inheritdoc />
    public Task DiscardWorkAsync(CancellationToken cancellationToken) =>
        CurrentTransaction().RollbackToSavepointAsync(WorkSavepoint, cancellationToken);

    /// <inheritdoc />
    public async Task SaveAnswerAsync(string key, StoredResponse response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        _ = CurrentTransaction();
        var headers = JsonSerializer.Serialize(response.Headers);
        var updated = await context.Set<IdempotencyRecord>()
            .Where(r => r.Key == key && r.CompletedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.StatusCode, (int?)response.StatusCode)
                    .SetProperty(r => r.ContentType, response.ContentType)
                    .SetProperty(r => r.ResponseHeaders, headers)
                    .SetProperty(r => r.ResponseBody, response.Body)
                    .SetProperty(r => r.CompletedAt, (DateTimeOffset?)clock.GetUtcNow()),
                cancellationToken).ConfigureAwait(false);
        if (updated != 1)
        {
            throw new InvalidOperationException("The idempotency claim to answer is missing.");
        }
    }

    private IDbContextTransaction CurrentTransaction() =>
        context.Database.CurrentTransaction
        ?? throw new InvalidOperationException("Idempotency runs inside the request transaction (TransactionPerRequestFilter).");
}
