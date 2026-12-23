using System.Text.Json;

namespace Sacco.Api.Tests;

/// <summary>One OpenAPI document per surface, each holding exactly its group (docs/13 §2, §12).</summary>
[Collection("api")]
public class OpenApiTests(ApiFactory api)
{
    [Fact]
    public async Task each_document_holds_only_its_surface()
    {
        var staff = await Paths("staff-v1");
        var member = await Paths("member-v1");
        var platform = await Paths("platform-v1");

        staff.ShouldContain("/api/v1/test/branches");
        staff.ShouldNotContain("/api/v1/me/test/profile");
        staff.ShouldNotContain("/api/v1/platform/test/tenants");
        member.ShouldBe(["/api/v1/me/test/profile"]);
        platform.ShouldBe(["/api/v1/platform/test/tenants"]);

        foreach (var document in new[] { staff, member, platform })
        {
            document.ShouldNotContain("/api/v1/test/ungrouped");
            document.ShouldNotContain(p => p.StartsWith("/health", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task integers_are_integers_in_the_contract()
    {
        using var document = await Document("staff-v1");
        var totalCount = Schema(document, "Page").GetProperty("properties").GetProperty("totalCount");

        totalCount.GetProperty("type").GetString().ShouldBe("integer");
        totalCount.TryGetProperty("pattern", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task money_is_a_string_in_the_contract()
    {
        using var document = await Document("staff-v1");
        var amount = Schema(document, "MoneyBody").GetProperty("properties").GetProperty("amount");

        amount.GetProperty("type").GetString().ShouldBe("string");
        amount.GetProperty("format").GetString().ShouldBe("decimal");
        amount.GetProperty("pattern").GetString().ShouldBe(@"^-?\d+(\.\d+)?$");
    }

    private async Task<List<string>> Paths(string name)
    {
        using var document = await Document(name);
        return document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
    }

    private async Task<JsonDocument> Document(string name)
    {
        using var client = api.CreateClient();
        var json = await client.GetStringAsync($"/openapi/{name}.json", TestContext.Current.CancellationToken);
        return JsonDocument.Parse(json);
    }

    private static JsonElement Schema(JsonDocument document, string name) =>
        document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(name);
}
