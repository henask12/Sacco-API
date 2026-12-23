using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Database.Tests;

[CollectionDefinition("database")]
public sealed class DatabaseGroup : ICollectionFixture<DatabaseFixture>;

/// <summary>
/// Migrates sacco_test from scratch as sacco_owner, then seeds two tenants with one branch each.
/// Connection strings come from SACCO_TEST_OWNER and SACCO_TEST_APP (never committed).
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public Guid TenantA { get; } = Guid.CreateVersion7();
    public Guid TenantB { get; } = Guid.CreateVersion7();
    public const string BranchA = "A-MAIN";
    public const string BranchB = "B-MAIN";

    public string OwnerConnectionString { get; } = Required("SACCO_TEST_OWNER");
    public string AppConnectionString { get; } = Required("SACCO_TEST_APP");
    public NpgsqlDataSource AppDataSource { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        AppDataSource = NpgsqlDataSource.Create(AppConnectionString);
        await using (var owner = new NpgsqlConnection(OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var drop = new NpgsqlCommand(
                """
                DO $$ DECLARE r record; BEGIN
                  FOR r IN SELECT tablename FROM pg_tables WHERE schemaname = 'sacco' AND tableowner = 'sacco_owner' LOOP
                    EXECUTE format('DROP TABLE IF EXISTS sacco.%I CASCADE', r.tablename);
                  END LOOP;
                END $$;
                """, owner);
            await drop.ExecuteNonQueryAsync();
        }

        await using (var context = new SaccoDbContext(
            new DbContextOptionsBuilder<SaccoDbContext>().UseSacco(OwnerConnectionString).Options, new TenantContext()))
        {
            await context.Database.MigrateAsync();
        }

        await using var seed = new NpgsqlConnection(OwnerConnectionString);
        await seed.OpenAsync();
        foreach (var (tenant, code) in new[] { (TenantA, "TA"), (TenantB, "TB") })
        {
            await using var t = new NpgsqlCommand(
                "INSERT INTO sacco.tenants (id, code, legal_name, display_name_en, display_name_am, status, created_at) VALUES (@id, @code, @code, @code, @code, 'ACTIVE', now())", seed);
            t.Parameters.AddWithValue("id", tenant);
            t.Parameters.AddWithValue("code", code);
            await t.ExecuteNonQueryAsync();
        }

        await InsertBranchAsOwner(seed, TenantA, BranchA);
        await InsertBranchAsOwner(seed, TenantB, BranchB);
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

    public async ValueTask DisposeAsync() => await AppDataSource.DisposeAsync();

    private static async Task InsertBranchAsOwner(NpgsqlConnection owner, Guid tenant, string code)
    {
        // RLS is forced, so even the owner must set the tenant for the transaction.
        await using var tx = await owner.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", owner, tx))
        {
            set.Parameters.AddWithValue("t", tenant.ToString());
            await set.ExecuteScalarAsync();
        }

        await using (var insert = new NpgsqlCommand(
            "INSERT INTO sacco.branches (id, tenant_id, code, name_en, name_am, status, version) VALUES (@id, @tenant, @code, @code, @code, 'ACTIVE', 1)", owner, tx))
        {
            insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insert.Parameters.AddWithValue("tenant", tenant);
            insert.Parameters.AddWithValue("code", code);
            await insert.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Set {name} (and SACCO_TEST_OWNER / SACCO_TEST_APP) to the sacco_test connection strings; see docs/16 §4.");
}
