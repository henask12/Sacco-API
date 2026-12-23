using Npgsql;

namespace Sacco.Database.Tests;

/// <summary>Guards every future migration: a table with tenant_id and no forced RLS fails the build (docs/04 §4.1, CLAUDE.md rule 2).</summary>
[Collection("database")]
public class RlsCatalogueTests(DatabaseFixture db)
{
    [Fact]
    public async Task every_tenant_table_has_forced_rls_and_the_isolation_policy()
    {
        await using var owner = new NpgsqlConnection(db.OwnerConnectionString);
        await owner.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname = 'tenant_isolation')
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'sacco' AND c.relkind IN ('r', 'p')
              AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped)
            ORDER BY c.relname
            """, owner);
        var tables = new List<(string Name, bool Rls, bool Forced, bool Policy)>();
        await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                tables.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3)));
            }
        }

        tables.ShouldNotBeEmpty();
        tables.Where(t => !t.Rls || !t.Forced || !t.Policy)
            .Select(t => $"{t.Name}: rls={t.Rls} forced={t.Forced} policy={t.Policy}")
            .ShouldBeEmpty();
    }
}
