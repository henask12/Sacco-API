using Serilog;
using Serilog.Formatting.Compact;

// The background worker (docs/04 §3): outbox relay, end of day, interest and other jobs arrive with their modules and
// connect as sacco_system. Phase 0 is the host only: it logs like the API, starts, and stops cleanly on Ctrl+C / SIGTERM.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSerilog(
    (services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(new RenderedCompactJsonFormatter()),
    preserveStaticLogger: true);

using var host = builder.Build();
await host.RunAsync();
