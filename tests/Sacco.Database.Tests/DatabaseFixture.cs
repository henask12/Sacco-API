using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sacco.Infrastructure.Persistence;
using Sacco.Testing;

namespace Sacco.Database.Tests;

[CollectionDefinition("database")]
public sealed class DatabaseGroup : ICollectionFixture<DatabaseFixture>;

/// <summary>Holds the sacco_test lock, migrates from scratch, then seeds two tenants with one branch each.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private IAsyncDisposable? databaseLock;

    public Guid TenantA { get; } = Guid.CreateVersion7();
    public Guid TenantB { get; } = Guid.CreateVersion7();
    public const string BranchA = "A-MAIN";
    public const string BranchB = "B-MAIN";

    public string OwnerConnectionString { get; } = TestDatabase.OwnerConnectionString;
    public string AppConnectionString { get; } = TestDatabase.AppConnectionString;
    public NpgsqlDataSource AppDataSource { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        databaseLock = await TestDatabase.LockAsync();
        AppDataSource = NpgsqlDataSource.Create(AppConnectionString);
        await TestDatabase.ResetAndMigrateAsync();
        await TestDatabase.SeedTenantAsync(TenantA, "TA", BranchA);
        await TestDatabase.SeedTenantAsync(TenantB, "TB", BranchB);
    }

    /// <summary>A context connected as sacco_app (RLS applies) for the given tenant, or none.</summary>
    public (SaccoDbContext Context, TenantContext Tenant) CreateContext(Guid? tenant, NpgsqlDataSource? dataSource = null)
    {
        var tenantContext = new TenantContext();
        if (tenant is { } id)
        {
            tenantContext.Set(id);
        }

        var options = new DbContextOptionsBuilder<SaccoDbContext>()
            .UseSacco(dataSource ?? AppDataSource)
            .AddTenantInterceptors(tenantContext)
            .Options;
        return (new SaccoDbContext(options, tenantContext), tenantContext);
    }

    public async ValueTask DisposeAsync()
    {
        await AppDataSource.DisposeAsync();
        if (databaseLock is not null)
        {
            await databaseLock.DisposeAsync();
        }
    }
}
