using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Sacco.Api.Hosting;

/// <summary>
/// The <c>Bearer</c> policy scheme every endpoint authenticates with. Until token validation lands (Phase 1A, docs/15)
/// it forwards to a handler that authenticates nobody, so protected endpoints answer 401 AUTH_REQUIRED.
/// </summary>
public static class AuthenticationSetup
{
    /// <summary>The default scheme name.</summary>
    public const string Bearer = "Bearer";

    internal const string PendingIam = "PendingIam";

    /// <summary>Registers the policy scheme, its placeholder target and authorization.</summary>
    public static IServiceCollection AddSaccoAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(Bearer)
            .AddPolicyScheme(Bearer, Bearer, options => options.ForwardDefaultSelector = _ => PendingIam)
            .AddScheme<AuthenticationSchemeOptions, PendingIamHandler>(PendingIam, displayName: null, configureOptions: null);
        services.AddAuthorization();
        return services;
    }
}

/// <summary>Authenticates nobody; challenges with 401 and <c>WWW-Authenticate: Bearer</c>. Replaced in Phase 1A.</summary>
internal sealed class PendingIamHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = AuthenticationSetup.Bearer;
        return Task.CompletedTask;
    }
}
