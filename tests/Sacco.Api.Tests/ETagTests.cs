using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Sacco.Api.Tests;

/// <summary>Conditional GET and optimistic concurrency (docs/13 §8: ETag / If-None-Match / If-Match).</summary>
[Collection("api")]
public class ETagTests(ApiFactory api)
{
    [Fact]
    public async Task get_has_an_etag_and_answers_304_when_unchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);

        using var first = await client.GetAsync("/api/v1/test/branches", ct);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var etag = first.Headers.ETag.ShouldNotBeNull();
        etag.IsWeak.ShouldBeTrue();
        first.Headers.CacheControl.ShouldNotBeNull().Private.ShouldBeTrue();
        first.Headers.CacheControl.NoCache.ShouldBeTrue();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test/branches");
        request.Headers.IfNoneMatch.Add(etag);
        using var second = await client.SendAsync(request, ct);

        second.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        (await second.Content.ReadAsByteArrayAsync(ct)).ShouldBeEmpty();
        second.Headers.ETag.ShouldBe(etag);
    }

    [Fact]
    public async Task a_large_response_is_streamed_without_a_hash_etag()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);

        using var response = await client.GetAsync("/api/v1/test/huge", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.ETag.ShouldBeNull();
        (await response.Content.ReadFromJsonAsync<List<string>>(ct)).ShouldNotBeNull().Count.ShouldBe(6000);
    }

    [Fact]
    public async Task a_version_etag_answers_304_without_a_body()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var created = await Create(client, ct);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/test/branches/{created.Id}");
        request.Headers.TryAddWithoutValidation("If-None-Match", "W/\"1\"");
        using var response = await client.SendAsync(request, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        (await response.Content.ReadAsByteArrayAsync(ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task update_needs_a_matching_if_match()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var created = await Create(client, ct);
        var path = $"/api/v1/test/branches/{created.Id}";

        using (var read = await client.GetAsync(path, ct))
        {
            read.Headers.ETag.ShouldNotBeNull().ToString().ShouldBe("W/\"1\"");
        }

        using (var none = await Put(client, path, ifMatch: null, ct))
        {
            none.StatusCode.ShouldBe((HttpStatusCode)428);
            (await Code(none, ct)).ShouldBe("PRECONDITION_REQUIRED");
        }

        using (var star = await Put(client, path, ifMatch: "*", ct))
        {
            star.StatusCode.ShouldBe((HttpStatusCode)428);
        }

        using (var stale = await Put(client, path, ifMatch: "W/\"0\"", ct))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
            (await Code(stale, ct)).ShouldBe("PRECONDITION_FAILED");
        }

        using (var current = await Put(client, path, ifMatch: "W/\"1\"", ct))
        {
            current.StatusCode.ShouldBe(HttpStatusCode.OK);
            current.Headers.ETag.ShouldNotBeNull().ToString().ShouldBe("W/\"2\"");
        }

        using var after = await client.GetAsync(path, ct);
        after.Headers.ETag.ShouldNotBeNull().ToString().ShouldBe("W/\"2\"");
        (await after.Content.ReadFromJsonAsync<BranchView>(ct)).ShouldNotBeNull().NameEn.ShouldBe("Renamed");
    }

    internal static async Task<BranchView> Create(HttpClient client, CancellationToken ct, string? code = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/test/branches")
        {
            Content = JsonContent.Create(new CreateBranch(code ?? NewCode(), "Branch", "ቅርንጫፍ")),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await client.SendAsync(request, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<BranchView>(ct)).ShouldNotBeNull();
    }

    internal static string NewCode() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    internal static async Task<string?> Code(HttpResponseMessage response, CancellationToken ct)
    {
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return problem.RootElement.GetProperty("code").GetString();
    }

    private static async Task<HttpResponseMessage> Put(HttpClient client, string path, string? ifMatch, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new RenameBranch("Renamed", "ተቀይሯል")) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request, ct);
    }
}
