using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Testing;

/// <summary>
/// sacco_test is shared by every test module, and `dotnet test` runs modules in parallel. Each module takes
/// <see cref="LockAsync"/> for its lifetime, then resets and migrates the database, so runs never overlap.
/// Connection strings come from SACCO_TEST_OWNER and SACCO_TEST_APP (never committed; see docs/16 §4).
/// </summary>
public static class TestDatabase
{
    private const long LockKey = 7_262_001;

    public static string OwnerConnectionString => Required("SACCO_TEST_OWNER");

    public static string AppConnectionString => Required("SACCO_TEST_APP");

    /// <summary>Waits for and holds the cross-process lock on sacco_test until disposed.</summary>
    public static async Task<IAsyncDisposable> LockAsync()
    {
        var builder = new NpgsqlConnectionStringBuilder(OwnerConnectionString) { Pooling = false, ApplicationName = "sacco-test-lock" };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using (var command = new NpgsqlCommand($"SELECT pg_advisory_lock({LockKey})", connection) { CommandTimeout = 600 })
        {
            await command.ExecuteNonQueryAsync();
        }

        return new Lock(connection);
    }

    /// <summary>Drops every table in schema sacco and applies all migrations as sacco_owner.</summary>
    public static async Task ResetAndMigrateAsync()
    {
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

        await using var context = new SaccoDbContext(
            new DbContextOptionsBuilder<SaccoDbContext>().UseSacco(OwnerConnectionString).Options, new TenantContext());
        await context.Database.MigrateAsync();
    }

    /// <summary>Inserts a tenant and one branch, as sacco_owner (RLS is forced, so the tenant is set for the transaction).</summary>
    public static async Task SeedTenantAsync(Guid tenant, string tenantCode, string branchCode)
    {
        await using var owner = new NpgsqlConnection(OwnerConnectionString);
        await owner.OpenAsync();
        await using (var t = new NpgsqlCommand(
            "INSERT INTO sacco.tenants (id, code, legal_name, display_name_en, display_name_am, status, created_at) VALUES (@id, @code, @code, @code, @code, 'ACTIVE', now())", owner))
        {
            t.Parameters.AddWithValue("id", tenant);
            t.Parameters.AddWithValue("code", tenantCode);
            await t.ExecuteNonQueryAsync();
        }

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
            insert.Parameters.AddWithValue("code", branchCode);
            await insert.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Set {name} (and SACCO_TEST_OWNER / SACCO_TEST_APP) to the sacco_test connection strings; see docs/16 §4.");

    private sealed class Lock(NpgsqlConnection connection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await using (var command = new NpgsqlCommand($"SELECT pg_advisory_unlock({LockKey})", connection))
            {
                await command.ExecuteNonQueryAsync();
            }

            await connection.DisposeAsync();
        }
    }
}
