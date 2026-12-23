using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Sacco.Application.Common;
using Sacco.Domain.Common;

namespace Sacco.Infrastructure.Persistence.Interceptors;

/// <summary>Stamps <c>TenantId</c> on new tenant-owned rows and refuses any change that crosses tenants (docs/04 §4.1).</summary>
public sealed class TenantStampingInterceptor(ITenantContext tenant) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Stamp(eventData.Context);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Stamp(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            var current = tenant.TenantId ?? throw new TenantMismatchException("No tenant in context");
            var property = entry.Property(nameof(ITenantOwned.TenantId));
            if (entry.State == EntityState.Added && (Guid)property.CurrentValue! == Guid.Empty)
            {
                property.CurrentValue = current;
                continue;
            }

            if (property.IsModified || (Guid)property.CurrentValue! != current)
            {
                throw new TenantMismatchException($"{entry.Metadata.ClrType.Name} does not belong to the current tenant.");
            }
        }
    }
}
