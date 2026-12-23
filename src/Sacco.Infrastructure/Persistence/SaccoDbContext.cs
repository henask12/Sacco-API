using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Sacco.Application.Common;
using Sacco.Domain.Common;
using Sacco.Domain.Organisation;
using Sacco.Domain.Tenancy;

namespace Sacco.Infrastructure.Persistence;

/// <summary>The SACCO database (schema <c>sacco</c>, snake_case). Tenant-owned entities get the named "Tenant" filter.</summary>
public sealed class SaccoDbContext(DbContextOptions<SaccoDbContext> options, ITenantContext tenant) : DbContext(options)
{
    /// <summary>Name of the tenant query filter.</summary>
    public const string TenantFilter = "Tenant";

    /// <summary>Platform table of SACCOs.</summary>
    public DbSet<Tenant> Tenants => Set<Tenant>();

    /// <summary>Branch offices (tenant-owned).</summary>
    public DbSet<Branch> Branches => Set<Branch>();

    /// <summary>The tenant the filter compares with; read per query, so one model serves every tenant.</summary>
    public Guid? CurrentTenantId => tenant.TenantId;

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema("sacco");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SaccoDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
        {
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(TenantFilter, TenantFilterFor(entityType.ClrType));
        }
    }

    // e => (Guid?)e.TenantId == this.CurrentTenantId — a null tenant matches nothing.
    private LambdaExpression TenantFilterFor(Type clrType)
    {
        var entity = Expression.Parameter(clrType, "e");
        var tenantId = Expression.Convert(Expression.Property(entity, nameof(ITenantOwned.TenantId)), typeof(Guid?));
        var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
        return Expression.Lambda(Expression.Equal(tenantId, current), entity);
    }
}
