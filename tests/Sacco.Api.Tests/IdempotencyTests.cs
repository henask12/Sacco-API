using System.Net;
using System.Net.Http.Json;

namespace Sacco.Api.Tests;

/// <summary>Idempotency-Key on creating requests (docs/13 §8): a retry returns the first answer and changes nothing.</summary>
[Collection("api")]
public class IdempotencyTests(ApiFactory api)
{
    private const string Replayed = "Idempotency-Replayed";

    [Fact]
    public async Task post_without_a_key_is_rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        using var response = await client.PostAsJsonAsync("/api/v1/test/branches", new CreateBranch(ETagTests.NewCode(), "x", "x"), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ETagTests.Code(response, ct)).ShouldBe("IDEMPOTENCY_KEY_REQUIRED");
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789X")]
    public async Task an_unusable_key_is_rejected(string key)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        using var response = await Post(client, key, new CreateBranch(ETagTests.NewCode(), "x", "x"), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ETagTests.Code(response, ct)).ShouldBe("IDEMPOTENCY_KEY_REQUIRED");
    }

    [Fact]
    public async Task a_replayed_key_returns_the_first_answer_and_creates_once()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Bole", "ቦሌ");

        using var first = await Post(client, key, body, ct);
        using var second = await Post(client, key, body, ct);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await second.Content.ReadAsStringAsync(ct)).ShouldBe(await first.Content.ReadAsStringAsync(ct));
        second.Headers.Location.ShouldBe(first.Headers.Location);
        first.Headers.Contains(Replayed).ShouldBeFalse();
        second.Headers.GetValues(Replayed).ShouldBe(["true"]);

        var codes = await client.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct);
        codes.ShouldNotBeNull().Count(c => c == body.Code).ShouldBe(1);
    }

    [Fact]
    public async Task the_same_key_with_another_body_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();

        using var first = await Post(client, key, new CreateBranch(ETagTests.NewCode(), "One", "One"), ct);
        using var second = await Post(client, key, new CreateBranch(ETagTests.NewCode(), "Two", "Two"), ct);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ETagTests.Code(second, ct)).ShouldBe("IDEMPOTENCY_KEY_REUSED");
    }

    [Fact]
    public async Task a_4xx_answer_is_stored_and_replayed()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var taken = new CreateBranch(ApiFactory.BranchA, "Taken", "Taken");

        using var first = await Post(client, key, taken, ct);
        first.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ETagTests.Code(first, ct)).ShouldBe("BR_CODE_TAKEN");

        using var second = await Post(client, key, taken, ct);
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        second.Headers.GetValues(Replayed).ShouldBe(["true"]);
        (await ETagTests.Code(second, ct)).ShouldBe("BR_CODE_TAKEN");
    }

    [Fact]
    public async Task a_refusal_keeps_its_answer_but_none_of_its_changes()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Refused", "Refused");

        using var first = await Post(client, key, body, ct, "/api/v1/test/branches/refused-after-save");
        using var second = await Post(client, key, body, ct, "/api/v1/test/branches/refused-after-save");

        first.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        second.Headers.GetValues(Replayed).ShouldBe(["true"]);
        (await client.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct)).ShouldNotBeNull().ShouldNotContain(body.Code);
    }

    [Fact]
    public async Task a_client_that_drops_after_the_work_gets_a_full_answer_on_retry()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Dropped", "Dropped");

        await Should.ThrowAsync<Exception>(() => Post(client, key, body, ct, "/api/v1/test/branches/abort-after-save"));
        using var retry = await Post(client, key, body, ct, "/api/v1/test/branches/abort-after-save");

        retry.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await retry.Content.ReadFromJsonAsync<BranchView>(ct)).ShouldNotBeNull().Code.ShouldBe(body.Code);
        (await Codes(client, ct)).Count(c => c == body.Code).ShouldBe(1);
    }

    [Fact]
    public async Task a_failure_while_writing_the_answer_keeps_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var body = new CreateBranch(ETagTests.NewCode(), "Unwritten", "Unwritten");

        using var response = await Post(client, Guid.NewGuid().ToString(), body, ct, "/api/v1/test/branches/fail-to-render");

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await Codes(client, ct)).ShouldNotContain(body.Code);
    }

    [Fact]
    public async Task a_duplicate_that_arrives_while_the_first_runs_gets_its_answer()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Gated", "Gated");
        var gate = TestEndpoints.Gates.GetOrAdd(body.Code, _ => new Gate());

        var first = Post(client, key, body, ct, "/api/v1/test/branches/gated");
        await gate.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        var duplicate = Post(client, key, body, ct, "/api/v1/test/branches/gated");
        await Task.Delay(300, ct);
        gate.Release.TrySetResult();

        using var one = await first;
        using var two = await duplicate;
        one.StatusCode.ShouldBe(HttpStatusCode.Created);
        two.StatusCode.ShouldBe(HttpStatusCode.Created);
        two.Headers.GetValues(Replayed).ShouldBe(["true"]);
        (await two.Content.ReadAsStringAsync(ct)).ShouldBe(await one.Content.ReadAsStringAsync(ct));
        (await Codes(client, ct)).Count(c => c == body.Code).ShouldBe(1);
    }

    [Fact]
    public async Task a_duplicate_that_waits_too_long_is_told_to_retry()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Slow", "Slow");
        var gate = TestEndpoints.Gates.GetOrAdd(body.Code, _ => new Gate());

        var first = Post(client, key, body, ct, "/api/v1/test/branches/gated");
        await gate.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        using (var waiting = await Post(client, key, body, ct, "/api/v1/test/branches/gated"))
        {
            waiting.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await ETagTests.Code(waiting, ct)).ShouldBe("IDEMPOTENCY_IN_PROGRESS");
        }

        gate.Release.TrySetResult();
        using var one = await first;
        one.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var later = await Post(client, key, body, ct, "/api/v1/test/branches/gated");
        later.Headers.GetValues(Replayed).ShouldBe(["true"]);
    }

    [Fact]
    public async Task a_returned_refusal_keeps_its_answer_but_none_of_its_changes()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Returned", "Returned");

        using var first = await Post(client, key, body, ct, "/api/v1/test/branches/returned-refusal-after-save");
        using var second = await Post(client, key, body, ct, "/api/v1/test/branches/returned-refusal-after-save");

        first.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        second.Headers.GetValues(Replayed).ShouldBe(["true"]);
        (await Codes(client, ct)).ShouldNotContain(body.Code);
    }

    [Fact]
    public async Task another_user_cannot_replay_my_key()
    {
        var ct = TestContext.Current.CancellationToken;
        using var mine = api.ClientFor("staff-1", api.TenantA);
        using var theirs = api.ClientFor("staff-2", api.TenantA);
        var key = Guid.NewGuid().ToString();

        using var first = await PostEmpty(mine, key, "/api/v1/test/whoami", ct);
        using var second = await PostEmpty(theirs, key, "/api/v1/test/whoami", ct);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ETagTests.Code(second, ct)).ShouldBe("IDEMPOTENCY_KEY_REUSED");
        (await second.Content.ReadAsStringAsync(ct)).ShouldNotContain("staff-1");
    }

    [Fact]
    public async Task the_same_key_with_another_query_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = api.ClientFor("staff-1", api.TenantA);
        var key = Guid.NewGuid().ToString();

        using var first = await PostEmpty(client, key, "/api/v1/test/whoami?mode=a", ct);
        using var second = await PostEmpty(client, key, "/api/v1/test/whoami?mode=b", ct);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ETagTests.Code(second, ct)).ShouldBe("IDEMPOTENCY_KEY_REUSED");
    }

    [Fact]
    public async Task keys_are_per_tenant()
    {
        var ct = TestContext.Current.CancellationToken;
        using var a = api.ClientFor("staff-a", api.TenantA);
        using var b = api.ClientFor("staff-b", api.TenantB);
        var key = Guid.NewGuid().ToString();
        var body = new CreateBranch(ETagTests.NewCode(), "Shared", "Shared");

        using var inA = await Post(a, key, body, ct);
        using var inB = await Post(b, key, body, ct);

        inA.StatusCode.ShouldBe(HttpStatusCode.Created);
        inB.StatusCode.ShouldBe(HttpStatusCode.Created);
        inB.Headers.Contains(Replayed).ShouldBeFalse();
        (await a.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct)).ShouldNotBeNull().ShouldContain(body.Code);
        (await b.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct)).ShouldNotBeNull().ShouldContain(body.Code);
    }

    private static async Task<List<string>> Codes(HttpClient client, CancellationToken ct) =>
        (await client.GetFromJsonAsync<List<string>>("/api/v1/test/branches", ct)).ShouldNotBeNull();

    private static async Task<HttpResponseMessage> PostEmpty(HttpClient client, string key, string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return await client.SendAsync(request, ct);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string key, CreateBranch body, CancellationToken ct, string path = "/api/v1/test/branches")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return await client.SendAsync(request, ct);
    }
}
