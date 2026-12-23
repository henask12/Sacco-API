using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Sacco.Api.Endpoints;
using Sacco.Application.Common.Errors;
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
        member.MapGet("/test/profile", () => "me");
        platform.MapGet("/test/tenants", () => "tenants");
    }

    public void MapUngrouped(IEndpointRouteBuilder root) => root.MapGet("/api/v1/test/ungrouped", () => "ungrouped");
}

/// <summary>A paged list, to check integers stay integers in the contract.</summary>
public sealed record Page(IReadOnlyList<string> Items, int TotalCount);

/// <summary>A money amount, to check it travels as a string.</summary>
public sealed record MoneyBody(decimal Amount);
