using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Routing;
using Sacco.Api.Json;

namespace Sacco.Api.Hosting;

/// <summary>JSON rules for every request and response (docs/13 §5).</summary>
public static class JsonSetup
{
    /// <summary>
    /// Numbers are numbers only (no "12" for 12), money and rates are strings via <see cref="DecimalStringConverter"/>,
    /// enums are upper snake codes (PENDING_APPROVAL) and never integers.
    /// </summary>
    public static JsonSerializerOptions Apply(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new DecimalStringConverter());
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false));
        return options;
    }

    /// <summary>Applies the rules to minimal APIs, and makes unreadable bodies throw so they become 400 field errors.</summary>
    public static IServiceCollection AddSaccoJson(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options => Apply(options.SerializerOptions));
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        return services;
    }
}
