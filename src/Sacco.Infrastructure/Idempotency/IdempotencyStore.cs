using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sacco.Application.Common;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Infrastructure.Idempotency;

/// <summary>
/// <see cref="IIdempotencyStore"/> on SaccoDbContext. Claims with INSERT … ON CONFLICT DO NOTHING (so a concurrent
/// duplicate sees the claim at once), completes and abandons with set-based updates that never touch the change tracker —
/// whatever the handler left tracked is never saved by accident.
/// </summary>
public sealed class IdempotencyStore(SaccoDbContext context, IUnitOfWork unitOfWork, ITenantContext tenant, TimeProvider clock) : IIdempotencyStore
{
    /// <inheritdoc />
    public Task<IdempotencyClaim> BeginAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            async ct =>
            {
                var tenantId = tenant.TenantId ?? throw new TenantMismatchException("No tenant in context");
                var inserted = await context.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO sacco.idempotency_records (id, tenant_id, key, method, path, request_hash, created_at)
                    VALUES ({Guid.CreateVersion7()}, {tenantId}, {request.Key}, {request.Method}, {request.Path}, {request.RequestHash}, {clock.GetUtcNow()})
                    ON CONFLICT (tenant_id, key) DO NOTHING
                    """,
                    ct).ConfigureAwait(false);
                if (inserted == 1)
                {
                    return new IdempotencyClaim(IdempotencyOutcome.Started);
                }

                var existing = await context.Set<IdempotencyRecord>().AsNoTracking()
                    .SingleOrDefaultAsync(r => r.Key == request.Key, ct).ConfigureAwait(false);
                if (existing is null)
                {
                    // Released between our insert and read (its request failed): the client's retry will claim it.
                    return new IdempotencyClaim(IdempotencyOutcome.InProgress);
                }

                if (existing.Method != request.Method || existing.Path != request.Path || existing.RequestHash != request.RequestHash)
                {
                    return new IdempotencyClaim(IdempotencyOutcome.Reused);
                }

                if (existing.CompletedAt is null || existing.StatusCode is not { } status)
                {
                    return new IdempotencyClaim(IdempotencyOutcome.InProgress);
                }

                var headers = existing.ResponseHeaders is { } json
                    ? JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []
                    : [];
                return new IdempotencyClaim(
                    IdempotencyOutcome.Completed,
                    new StoredResponse(status, existing.ContentType, headers, existing.ResponseBody ?? string.Empty));
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task CompleteAsync(string key, StoredResponse response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        var headers = JsonSerializer.Serialize(response.Headers);
        return unitOfWork.ExecuteAsync(
            ct => context.Set<IdempotencyRecord>()
                .Where(r => r.Key == key && r.CompletedAt == null)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.StatusCode, (int?)response.StatusCode)
                        .SetProperty(r => r.ContentType, response.ContentType)
                        .SetProperty(r => r.ResponseHeaders, headers)
                        .SetProperty(r => r.ResponseBody, response.Body)
                        .SetProperty(r => r.CompletedAt, (DateTimeOffset?)clock.GetUtcNow()),
                    ct),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task AbandonAsync(string key, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(
            ct => context.Set<IdempotencyRecord>().Where(r => r.Key == key && r.CompletedAt == null).ExecuteDeleteAsync(ct),
            cancellationToken);
}
