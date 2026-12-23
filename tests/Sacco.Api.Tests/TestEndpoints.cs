using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Sacco.Api.Endpoints;
using Sacco.Api.Http;
using Sacco.Application.Common.Errors;
using Sacco.Domain.Organisation;
using Sacco.Infrastructure.Persistence;

namespace Sacco.Api.Tests;

/// <summary>Endpoints that exist only in tests, to drive the host's error, tenant and transaction behaviour.</summary>
public sealed class TestEndpoints : IEndpointModule
{
    public const string SecretMessage = "secret-internal-detail-7f3a";

    public void Map(IEndpointRouteBuilder staff, IEndpointRouteBuilder member, IEndpointRouteBuilder platform)
    {
        staff.MapGet("/test/boom", string () => throw new InvalidOperationException(SecretMessage));
        staff.MapGet("/test/rule", string () => throw new BusinessRuleException("TEST_RULE", "A test rule was broken"));
        staff.MapGet("/test/validate", string () => throw new RequestValidationException(new Dictionary<string, string[]> { ["name"] = ["Required"] }));
        staff.MapGet("/test/branches", async (SaccoDbContext db, CancellationToken ct) => await db.Branches.Select(b => b.Code).ToListAsync(ct));
        staff.MapGet("/test/page", () => new Page(["a", "b"], 2));
        staff.MapPost("/test/echo-money", (MoneyBody body) => body);
        staff.MapGet("/test/big", () => Enumerable.Range(0, 100).Select(i => $"branch-name-number-{i:D4}").ToList());
        staff.MapGet("/test/branches/{id:guid}", async (Guid id, SaccoDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException();
            http.Response.Headers.ETag = ETags.ForVersion(branch.Version);
            return BranchView.Of(branch);
        });
        staff.MapPut("/test/branches/{id:guid}", async (Guid id, RenameBranch body, SaccoDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException();
            ETags.RequireIfMatch(http, branch.Version);
            branch.Rename(body.NameEn, body.NameAm);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.ETag = ETags.ForVersion(branch.Version);
            return BranchView.Of(branch);
        });
        staff.MapPost("/test/branches", async (CreateBranch body, SaccoDbContext db, CancellationToken ct) =>
        {
            if (await db.Branches.AnyAsync(b => b.Code == body.Code, ct))
            {
                throw new BusinessRuleException("BR_CODE_TAKEN", "The branch code is already used");
            }

            var branch = Branch.Create(body.Code, body.NameEn, body.NameAm);
            db.Branches.Add(branch);
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/v1/test/branches/{branch.Id}", BranchView.Of(branch));
        }).RequireIdempotency();
        staff.MapPost("/test/branches/refused-after-save", async (CreateBranch body, SaccoDbContext db, CancellationToken ct) =>
        {
            db.Branches.Add(Branch.Create(body.Code, body.NameEn, body.NameAm));
            await db.SaveChangesAsync(ct);
            return string.IsNullOrEmpty(body.Code) ? "unreachable" : throw new BusinessRuleException("TEST_REFUSED", "Refused after saving");
        }).RequireIdempotency();
        staff.MapPost("/test/branches/abort-after-save", async (CreateBranch body, SaccoDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var branch = await Save(db, body, ct);
            if (AbortedOnce.TryAdd(body.Code, true))
            {
                http.Abort(); // the client is gone after the work is done
            }

            return TypedResults.Created($"/api/v1/test/branches/{branch.Id}", BranchView.Of(branch));
        }).RequireIdempotency();
        staff.MapPost("/test/branches/fail-to-render", async (CreateBranch body, SaccoDbContext db, CancellationToken ct) =>
        {
            await Save(db, body, ct);
            return new ThrowingResult();
        }).RequireIdempotency();
        staff.MapPost("/test/branches/returned-refusal-after-save", async (CreateBranch body, SaccoDbContext db, CancellationToken ct) =>
        {
            await Save(db, body, ct);
            return TypedResults.Problem(statusCode: 422, title: "Refused after saving", extensions: new Dictionary<string, object?> { ["code"] = "TEST_REFUSED" });
        }).RequireIdempotency();
        staff.MapPost("/test/branches/plain-refusal-after-save", async (CreateBranch body, SaccoDbContext db, CancellationToken ct) =>
        {
            await Save(db, body, ct);
            return TypedResults.Problem(statusCode: 422, title: "Refused after saving", extensions: new Dictionary<string, object?> { ["code"] = "TEST_REFUSED" });
        });
        staff.MapPost("/test/branches/gated", async (CreateBranch body, SaccoDbContext db, CancellationToken ct) =>
        {
            var branch = await Save(db, body, ct);
            var gate = Gates.GetOrAdd(body.Code, _ => new Gate());
            gate.Arrived.TrySetResult();
            await gate.Release.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            return TypedResults.Created($"/api/v1/test/branches/{branch.Id}", BranchView.Of(branch));
        }).RequireIdempotency();
        staff.MapPost("/test/whoami", (HttpContext http, string? mode) =>
            new { who = http.User.FindFirstValue("sub"), mode }).RequireIdempotency();
        staff.MapGet("/test/huge", () => Enumerable.Range(0, 6000).Select(i => $"row-{i:D6}-{new string('x', 48)}").ToList());
        staff.MapGet("/test/coded-500", string () => throw new AppException("DB_DOWN", "Connection to 10.0.0.5 failed", 503));
        staff.MapGet("/test/not-found-with-inner", string () => throw new NotFoundException("Member 0911223344 not found", new InvalidOperationException()));
        member.MapGet("/test/profile", () => "me");
        platform.MapGet("/test/tenants", () => "tenants");
    }

    /// <summary>Codes whose first request was aborted after its work.</summary>
    public static readonly ConcurrentDictionary<string, bool> AbortedOnce = new(StringComparer.Ordinal);

    /// <summary>Gates that hold /test/branches/gated until a test releases them.</summary>
    public static readonly ConcurrentDictionary<string, Gate> Gates = new(StringComparer.Ordinal);

    private static async Task<Branch> Save(SaccoDbContext db, CreateBranch body, CancellationToken ct)
    {
        var branch = Branch.Create(body.Code, body.NameEn, body.NameAm);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);
        return branch;
    }

    public void MapUngrouped(IEndpointRouteBuilder root) => root.MapGet("/api/v1/test/ungrouped", () => "ungrouped");
}

/// <summary>A paged list, to check integers stay integers in the contract.</summary>
public sealed record Page(IReadOnlyList<string> Items, int TotalCount);

/// <summary>A money amount, to check it travels as a string.</summary>
public sealed record MoneyBody(decimal Amount);

public sealed record CreateBranch(string Code, string NameEn, string NameAm);

public sealed record RenameBranch(string NameEn, string NameAm);

public sealed record BranchView(Guid Id, string Code, string NameEn, long Version)
{
    public static BranchView Of(Branch branch) => new(branch.Id, branch.Code, branch.NameEn, branch.Version);
}

/// <summary>Lets a test hold a request inside its handler.</summary>
public sealed class Gate
{
    public TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>A result that fails while it is being written.</summary>
public sealed class ThrowingResult : IResult
{
    public Task ExecuteAsync(HttpContext httpContext) => throw new InvalidOperationException("writing the answer failed");
}
