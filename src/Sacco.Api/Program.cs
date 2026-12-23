using Sacco.Api.Endpoints;
using Sacco.Api.Hosting;
using Sacco.Api.Http;
using Sacco.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddSaccoLogging();
builder.Services.AddSaccoProblemDetails();
builder.Services.AddSaccoJson();
builder.Services.AddSaccoOpenApi();
builder.Services.AddSaccoCompression();
builder.Services.AddSaccoRateLimiting();
builder.Services.AddSaccoPersistence(sp => sp.GetRequiredService<IConfiguration>().GetConnectionString("SaccoApp"));
builder.Services.AddSaccoAuthentication();
builder.Services.AddSaccoHealth();

var app = builder.Build();

// Order matters: the correlation ID wraps everything that logs; errors become ProblemDetails before routing;
// the tenant comes from the authenticated principal only; callers are rate limited by who they are, before authorization.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSaccoRequestLogging();
app.UseResponseCompression();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseRateLimiter();
app.UseAuthorization();
app.UseIdempotencyBuffering();
app.UseMiddleware<ConditionalGetMiddleware>();

app.MapSaccoHealth();
app.MapSaccoOpenApi();
app.MapSurfaces();

await app.RunAsync();

/// <summary>Entry point, visible to the API tests (WebApplicationFactory).</summary>
public partial class Program;
