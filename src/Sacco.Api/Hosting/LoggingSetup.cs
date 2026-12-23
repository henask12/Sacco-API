using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Sacco.Api.Hosting;

/// <summary>Serilog: compact JSON to the console, levels from configuration, extra sinks from DI (tests record events).</summary>
public static class LoggingSetup
{
    /// <summary>Replaces the default logging with Serilog.</summary>
    public static WebApplicationBuilder AddSaccoLogging(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSerilog(
            (services, logger) => logger
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .WriteTo.Console(new RenderedCompactJsonFormatter()),
            preserveStaticLogger: true);
        return builder;
    }

    /// <summary>
    /// One line per request. The exception handler already logs a 500's exception at Error, so the request line for a
    /// handled 5xx is a Warning (one Error per failure); an exception that escaped everything stays Error; health is Debug.
    /// </summary>
    public static IApplicationBuilder UseSaccoRequestLogging(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The host's own logger: the static Log.Logger is deliberately left silent (preserveStaticLogger), so the
        // middleware must not fall back to it.
        var logger = app.ApplicationServices.GetRequiredService<Serilog.ILogger>();
        return app.UseSerilogRequestLogging(options =>
        {
            options.Logger = logger;
            options.GetLevel = (context, _, exception) =>
                exception is not null ? LogEventLevel.Error
                : context.Response.StatusCode >= 500 ? LogEventLevel.Warning
                : context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) ? LogEventLevel.Debug
                : LogEventLevel.Information;
        });
    }
}
