using Sacco.Api.Endpoints;
using Sacco.Api.Hosting;
using Sacco.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddSaccoLogging();
builder.Services.AddSaccoProblemDetails();
builder.Services.AddSaccoPersistence(sp => sp.GetRequiredService<IConfiguration>().GetConnectionString("SaccoApp"));
builder.Services.AddSaccoAuthentication();
builder.Services.AddSaccoHealth();

var app = builder.Build();

// Order matters: the correlation ID wraps everything that logs; errors become ProblemDetails before routing;
// the tenant comes from the authenticated principal only, before authorization and the endpoints.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSaccoRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.MapSaccoHealth();
app.MapSurfaces();

await app.RunAsync();

/// <summary>Entry point, visible to the API tests (WebApplicationFactory).</summary>
public partial class Program;
