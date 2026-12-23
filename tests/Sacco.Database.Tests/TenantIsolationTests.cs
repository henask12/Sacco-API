using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Sacco.Domain.Organisation;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Database.Tests;

/// <summary>docs/04 §4.1 layers 2 and 3, and the Phase 0 exit criterion: filtered by EF and blocked by RLS.</summary>
[Collection("database")]
public class TenantIsolationTests(DatabaseFixture db)
{
    private static string Code() => $"T-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    [Fact]
    public async Task ef_filter_returns_only_the_current_tenants_branches()
    {
        var (context, _) = db.CreateContext(db.TenantA);
        await using var _1 = context;
        var branches = await new UnitOfWork(context).ExecuteAsync(ct => context.Branches.ToListAsync(ct), TestContext.Current.CancellationToken);
        branches.ShouldNotBeEmpty();
        branches.ShouldAllBe(b => b.TenantId == db.TenantA);
        branches.Select(b => b.Code).ShouldContain(DatabaseFixture.BranchA);
        branches.Select(b => b.Code).ShouldNotContain(DatabaseFixture.BranchB);
        // The filter is EF's own, not just RLS: the SQL carries the tenant predicate.
        context.Branches.ToQueryString().ShouldContain(".tenant_id = @");
    }

    [Fact]
    public async Task rls_blocks_another_tenants_rows_even_without_the_ef_filter()
    {
        var (context, _) = db.CreateContext(db.TenantA);
        await using var _1 = context;
        var codes = await new UnitOfWork(context).ExecuteAsync(
            ct => context.Branches.IgnoreQueryFilters().Select(b => b.Code).ToListAsync(ct), TestContext.Current.CancellationToken);
        codes.ShouldContain(DatabaseFixture.BranchA);
        codes.ShouldNotContain(DatabaseFixture.BranchB);
    }

    [Fact]
    public async Task nothing_is_visible_without_a_transaction()
    {
        var (context, _) = db.CreateContext(db.TenantA);
        await using var _1 = context;
        (await context.Branches.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task nothing_is_visible_without_a_tenant()
    {
        var (context, _) = db.CreateContext(tenant: null);
        await using var _1 = context;
        var count = await new UnitOfWork(context).ExecuteAsync(
            ct => context.Branches.IgnoreQueryFilters().CountAsync(ct), TestContext.Current.CancellationToken);
        count.ShouldBe(0);
    }

    [Fact]
    public async Task insert_is_stamped_with_the_current_tenant()
    {
        var code = Code();
        var (context, _) = db.CreateContext(db.TenantA);
        await using (context)
        {
            await new UnitOfWork(context).ExecuteAsync(async ct =>
            {
                context.Branches.Add(Branch.Create(code, "Gerji", "ገርጂ"));
                return await context.SaveChangesAsync(ct);
            }, TestContext.Current.CancellationToken);
        }

        var (check, _) = db.CreateContext(db.TenantA);
        await using var _1 = check;
        var saved = await new UnitOfWork(check).ExecuteAsync(ct => check.Branches.SingleAsync(b => b.Code == code, ct), TestContext.Current.CancellationToken);
        saved.TenantId.ShouldBe(db.TenantA);
    }

    [Fact]
    public async Task insert_for_another_tenant_is_rejected()
    {
        var (context, _) = db.CreateContext(db.TenantA);
        await using var _1 = context;
        var uow = new UnitOfWork(context);
        await Should.ThrowAsync<TenantMismatchException>(() => uow.ExecuteAsync(async ct =>
        {
            var branch = Branch.Create(Code(), "Other", "ሌላ");
            context.Branches.Add(branch);
            context.Entry(branch).Property(nameof(Branch.TenantId)).CurrentValue = db.TenantB;
            return await context.SaveChangesAsync(ct);
        }, TestContext.Current.CancellationToken));

        var error = await Should.ThrowAsync<PostgresException>(() => uow.ExecuteAsync(
            ct => context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO sacco.branches (id, tenant_id, code, name_en, name_am, status, version) VALUES ({Guid.CreateVersion7()}, {db.TenantB}, {Code()}, 'x', 'x', 'ACTIVE', 1)", ct),
            TestContext.Current.CancellationToken));
        error.SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task the_tenant_setting_ends_with_the_transaction()
    {
        var (context, _) = db.CreateContext(db.TenantA);
        await using var _1 = context;
        var ct = TestContext.Current.CancellationToken;
        await context.Database.OpenConnectionAsync(ct);
        await using (var tx = await context.Database.BeginTransactionAsync(ct))
        {
            (await Setting(context, ct)).ShouldBe(db.TenantA.ToString());
            await tx.CommitAsync(ct);
        }

        (await Setting(context, ct)).ShouldBeNullOrEmpty();
    }

    private static async Task<string?> Setting(SaccoDbContext context, CancellationToken ct)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "SELECT current_setting('app.tenant_id', true)";
        return (string?)await command.ExecuteScalarAsync(ct);
    }
}
