using System.Data.Common;
using Npgsql;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Database.Tests;

/// <summary>Raw SQL (reports, the posting engine) gets the same tenant guarantee as EF, and pooled connections never carry a tenant over.</summary>
[Collection("database")]
public class RawSqlTenancyTests(DatabaseFixture db)
{
    [Fact]
    public async Task connection_factory_sees_only_the_current_tenant()
    {
        var tenant = new TenantContext();
        tenant.Set(db.TenantA);
        var codes = new List<string>();
        await using (var connection = await new TenantConnectionFactory(db.AppDataSource, tenant).OpenAsync(TestContext.Current.CancellationToken))
        {
            codes.AddRange(await Codes(connection.Connection, connection.Transaction));
            await connection.CommitAsync(TestContext.Current.CancellationToken);
        }

        codes.ShouldContain(DatabaseFixture.BranchA);
        codes.ShouldNotContain(DatabaseFixture.BranchB);
    }

    [Fact]
    public async Task connection_factory_refuses_to_open_without_a_tenant()
    {
        var factory = new TenantConnectionFactory(db.AppDataSource, new TenantContext());
        var error = await Should.ThrowAsync<TenantMismatchException>(() => factory.OpenAsync(TestContext.Current.CancellationToken));
        error.Message.ShouldBe("No tenant in context");
    }

    [Fact]
    public async Task pool_reuse_never_leaks_the_previous_tenant()
    {
        // One physical connection, and no reset on return to the pool, so only the transaction-scoped setting protects us.
        var builder = new NpgsqlConnectionStringBuilder(db.AppConnectionString) { MaxPoolSize = 1, NoResetOnClose = true, ApplicationName = "pool-reuse-test" };
        await using var single = NpgsqlDataSource.Create(builder.ConnectionString);
        var ct = TestContext.Current.CancellationToken;

        var a = new TenantContext();
        a.Set(db.TenantA);
        int pidA;
        await using (var connection = await new TenantConnectionFactory(single, a).OpenAsync(ct))
        {
            pidA = await BackendPid(connection.Connection, connection.Transaction);
            (await Codes(connection.Connection, connection.Transaction)).ShouldBe([DatabaseFixture.BranchA], ignoreOrder: true);
            await connection.CommitAsync(ct);
        }

        var b = new TenantContext();
        b.Set(db.TenantB);
        await using (var connection = await new TenantConnectionFactory(single, b).OpenAsync(ct))
        {
            (await BackendPid(connection.Connection, connection.Transaction)).ShouldBe(pidA, "the pool must hand back the same physical connection");
            var codes = await Codes(connection.Connection, connection.Transaction);
            codes.ShouldContain(DatabaseFixture.BranchB);
            codes.ShouldNotContain(DatabaseFixture.BranchA);
            await connection.CommitAsync(ct);
        }

        await using var plain = await single.OpenConnectionAsync(ct);
        (await BackendPid(plain, null)).ShouldBe(pidA);
        (await Codes(plain, null)).ShouldBeEmpty();
    }

    [Fact]
    public async Task disposing_without_commit_rolls_back()
    {
        var tenant = new TenantContext();
        tenant.Set(db.TenantA);
        var factory = new TenantConnectionFactory(db.AppDataSource, tenant);
        var code = $"RB-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        var ct = TestContext.Current.CancellationToken;

        await using (var connection = await factory.OpenAsync(ct))
        {
            await using var insert = connection.Connection.CreateCommand();
            insert.Transaction = connection.Transaction;
            insert.CommandText = "INSERT INTO sacco.branches (id, tenant_id, code, name_en, name_am, status, version) VALUES (gen_random_uuid(), @t, @c, 'x', 'x', 'ACTIVE', 1)";
            insert.Parameters.Add(new NpgsqlParameter("t", db.TenantA));
            insert.Parameters.Add(new NpgsqlParameter("c", code));
            await insert.ExecuteNonQueryAsync(ct);
        }

        await using var check = await factory.OpenAsync(ct);
        (await Codes(check.Connection, check.Transaction)).ShouldNotContain(code);
    }

    private static async Task<List<string>> Codes(DbConnection connection, DbTransaction? transaction)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT code FROM sacco.branches";
        var codes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    private static async Task<int> BackendPid(DbConnection connection, DbTransaction? transaction)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT pg_backend_pid()";
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
