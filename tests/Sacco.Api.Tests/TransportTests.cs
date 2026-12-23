using System.Net;
using System.Text.Json;

namespace Sacco.Api.Tests;

/// <summary>Money over HTTP, compression and rate limiting (docs/13 §5, §8, §11).</summary>
[Collection("api")]
public class TransportTests(ApiFactory api)
{
    [Fact]
    public async Task money_round_trips_as_a_string()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);

        using (var ok = await client.PostAsync("/api/v1/test/echo-money", Json("""{ "amount": "1250.10" }"""), ct))
        {
            ok.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await ok.Content.ReadAsStringAsync(ct)).ShouldBe("""{"amount":"1250.10"}""");
        }

        using var number = await client.PostAsync("/api/v1/test/echo-money", Json("""{ "amount": 1250.10 }"""), ct);
        number.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await number.Content.ReadAsStringAsync(ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED");
        problem.RootElement.GetProperty("errors").GetProperty("amount")[0].GetString().ShouldBe("Must be a decimal string such as \"1250.00\"");
    }

    [Fact]
    public async Task json_responses_are_compressed()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        client.DefaultRequestHeaders.Add("Accept-Encoding", "br");

        using var response = await client.GetAsync("/api/v1/test/big", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.ShouldBe(["br"]);
    }

    [Fact]
    public async Task too_many_requests_get_a_429_problem()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var limited = api.WithWebHostBuilder(b => b.UseSetting("RateLimiting:PermitLimit", "2"));
        using var first = ApiFactory.ClientFor(limited, "rate-1", api.TenantA);

        (await first.GetAsync("/api/v1/test/branches", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await first.GetAsync("/api/v1/test/branches", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var refused = await first.GetAsync("/api/v1/test/branches", ct);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.ShouldNotBeNull();
        using var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("RATE_LIMITED");

        using var other = ApiFactory.ClientFor(limited, "rate-2", api.TenantA);
        (await other.GetAsync("/api/v1/test/branches", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var anonymous = limited.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            (await anonymous.GetAsync("/health/live", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    private static StringContent Json(string body) => new(body, System.Text.Encoding.UTF8, "application/json");
}
