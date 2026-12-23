using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sacco.Api.Endpoints;
using Sacco.Testing;
using Serilog.Core;
using Serilog.Events;

namespace Sacco.Api.Tests;

[CollectionDefinition("api")]
public sealed class ApiGroup : ICollectionFixture<ApiFactory>;

/// <summary>The real host in environment Testing, against sacco_test, with the test scheme, test endpoints and a recording log sink.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private IAsyncDisposable? databaseLock;

    public Guid TenantA { get; } = Guid.CreateVersion7();
    public Guid TenantB { get; } = Guid.CreateVersion7();
    public const string BranchA = "A-MAIN";
    public const string BranchB = "B-MAIN";

    public RecordingSink Logs { get; } = new();

    public async ValueTask InitializeAsync()
    {
        databaseLock = await TestDatabase.LockAsync();
        await TestDatabase.ResetAndMigrateAsync();
        await TestDatabase.SeedTenantAsync(TenantA, "TA", BranchA);
        await TestDatabase.SeedTenantAsync(TenantB, "TB", BranchB);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (databaseLock is not null)
        {
            await databaseLock.DisposeAsync();
        }
    }

    /// <summary>A client for a user, optionally in a tenant; null user sends no credentials.</summary>
    public HttpClient ClientFor(string? user, Guid? tenant = null) => ClientFor(this, user, tenant);

    public static HttpClient ClientFor(WebApplicationFactory<Program> factory, string? user, Guid? tenant = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateClient();
        if (user is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user);
        }

        if (tenant is { } id)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, id.ToString());
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:SaccoApp", TestDatabase.AppConnectionString);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILogEventSink>(Logs);
            services.AddSingleton<IEndpointModule, TestEndpoints>();
            services.AddAuthentication(o => o.DefaultScheme = TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        });
    }
}

/// <summary>Keeps every log event so tests can assert on what was logged.</summary>
public sealed class RecordingSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> events = new();

    public IReadOnlyCollection<LogEvent> Events => events;

    public void Emit(LogEvent logEvent) => events.Enqueue(logEvent);

    public IEnumerable<LogEvent> ForCorrelation(string correlationId) =>
        events.Where(e => e.Properties.TryGetValue("CorrelationId", out var value) && value is ScalarValue { Value: string id } && id == correlationId);
}
