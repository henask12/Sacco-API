using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;
using Sacco.Testing;
using Serilog.Events;

namespace Sacco.Api.Tests;

/// <summary>Phase 0 host behaviour: ProblemDetails, correlation ID, tenant resolution, health (docs/13 §7, docs/04 §4.1).</summary>
[Collection("api")]
public partial class HostTests(ApiFactory api)
{
    private const string CorrelationHeader = "X-Correlation-ID";

    [Fact]
    public async Task unexpected_error_is_a_500_problem_without_internals_and_is_logged()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        var correlation = $"boom-{Guid.NewGuid():N}";
        client.DefaultRequestHeaders.Add(CorrelationHeader, correlation);

        using var response = await client.GetAsync("/api/v1/test/boom", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().ShouldBe("INTERNAL_ERROR");
        problem.RootElement.GetProperty("title").GetString().ShouldBe("An unexpected error occurred");
        problem.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.ShouldNotContain(TestEndpoints.SecretMessage);

        var errors = api.Logs.ForCorrelation(correlation).Where(e => e.Level >= LogEventLevel.Error).ToList();
        errors.Count.ShouldBe(1);
        errors[0].Exception.ShouldBeOfType<InvalidOperationException>();

        // The request line is still written, as a Warning: the Error above is the one alarm per failure.
        api.Logs.ForCorrelation(correlation).ShouldContain(e => e.Level == LogEventLevel.Warning && e.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task business_rule_is_422_with_its_code()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        using var response = await client.GetAsync("/api/v1/test/rule", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var problem = await Problem(response);
        problem.RootElement.GetProperty("code").GetString().ShouldBe("TEST_RULE");
        problem.RootElement.GetProperty("title").GetString().ShouldBe("A test rule was broken");
    }

    [Fact]
    public async Task validation_is_400_with_field_errors()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        using var response = await client.GetAsync("/api/v1/test/validate", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = await Problem(response);
        problem.RootElement.GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED");
        problem.RootElement.GetProperty("errors").GetProperty("name")[0].GetString().ShouldBe("Required");
    }

    [Fact]
    public async Task a_returned_refusal_rolls_back_without_idempotency()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var code = ETagTests.NewCode();

        using var response = await client.PostAsJsonAsync("/api/v1/test/branches/plain-refusal-after-save", new CreateBranch(code, "x", "x"), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await client.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct)).ShouldNotBeNull().ShouldNotContain(code);
    }

    [Fact]
    public async Task a_coded_error_with_a_5xx_status_is_an_unexpected_error()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        var correlation = $"coded-{Guid.NewGuid():N}";
        client.DefaultRequestHeaders.Add(CorrelationHeader, correlation);

        using var response = await client.GetAsync("/api/v1/test/coded-500", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        using var problem = await Problem(response);
        problem.RootElement.GetProperty("code").GetString().ShouldBe("INTERNAL_ERROR");
        problem.RootElement.GetRawText().ShouldNotContain("10.0.0.5");
        api.Logs.ForCorrelation(correlation).Count(e => e.Level >= LogEventLevel.Error).ShouldBe(1);
    }

    [Fact]
    public async Task a_not_found_built_with_an_inner_exception_stays_404_and_quiet()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        using var response = await client.GetAsync("/api/v1/test/not-found-with-inner", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var problem = await Problem(response);
        problem.RootElement.GetProperty("code").GetString().ShouldBe("NOT_FOUND");
        problem.RootElement.GetRawText().ShouldNotContain("0911223344");
    }

    [Theory]
    [InlineData("abc-123", "abc-123")]
    [InlineData("bad id!", null)]
    [InlineData(null, null)]
    public async Task correlation_id_is_echoed_or_generated(string? sent, string? expected)
    {
        using var client = api.CreateClient();
        if (sent is not null)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation(CorrelationHeader, sent);
        }

        using var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        var echoed = response.Headers.GetValues(CorrelationHeader).Single();
        if (expected is not null)
        {
            echoed.ShouldBe(expected);
        }
        else
        {
            GeneratedId().IsMatch(echoed).ShouldBeTrue($"'{echoed}' is not a generated id");
        }
    }

    [Fact]
    public async Task tenant_endpoint_needs_a_principal_and_a_tenant()
    {
        var ct = TestContext.Current.CancellationToken;
        using (var anonymous = api.ClientFor(null))
        using (var response = await anonymous.GetAsync("/api/v1/test/branches", ct))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var problem = await Problem(response);
            problem.RootElement.GetProperty("code").GetString().ShouldBe("AUTH_REQUIRED");
        }

        using (var noTenant = api.ClientFor("staff-1"))
        using (var response = await noTenant.GetAsync("/api/v1/test/branches", ct))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            using var problem = await Problem(response);
            problem.RootElement.GetProperty("code").GetString().ShouldBe("TENANT_REQUIRED");
        }

        using var tenantA = api.ClientFor("staff-1", api.TenantA);
        var codes = await tenantA.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct);
        codes.ShouldNotBeNull();
        codes.ShouldContain(ApiFactory.BranchA);
        codes.ShouldNotContain(ApiFactory.BranchB);
    }

    [Fact]
    public async Task tenant_never_comes_from_the_query_or_headers()
    {
        using var client = api.ClientFor("staff-1", api.TenantA);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", api.TenantB.ToString());

        var codes = await client.GetFromJsonAsync<List<string>>($"/api/v1/test/branches?tenant_id={api.TenantB}", TestContext.Current.CancellationToken);

        codes.ShouldNotBeNull();
        codes.ShouldContain(ApiFactory.BranchA);
        codes.ShouldNotContain(ApiFactory.BranchB);
    }

    [Fact]
    public async Task health_live_and_ready()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.CreateClient();
        (await client.GetStringAsync("/health/live", ct)).ShouldBe("Healthy");
        (await client.GetStringAsync("/health/ready", ct)).ShouldBe("Healthy");

        var wrong = new NpgsqlConnectionStringBuilder(TestDatabase.AppConnectionString) { Password = "wrong-password" }.ConnectionString;
        await using var broken = api.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:SaccoApp", wrong));
        using var brokenClient = broken.CreateClient();
        using (var ready = await brokenClient.GetAsync("/health/ready", ct))
        {
            ready.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await ready.Content.ReadAsStringAsync(ct)).ShouldNotContain("password", Case.Insensitive);
        }

        using var live = await brokenClient.GetAsync("/health/live", ct);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<JsonDocument> Problem(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        problem.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        return problem;
    }

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex GeneratedId();
}
