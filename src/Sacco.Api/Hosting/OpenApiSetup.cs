using Microsoft.OpenApi;
using Sacco.Api.Endpoints;

namespace Sacco.Api.Hosting;

/// <summary>
/// One OpenAPI document per surface (staff-v1, member-v1, platform-v1), each holding exactly its group — an endpoint without a
/// group is in none (docs/13 §2, §12). Generated at build into src/Sacco.Api/openapi/ and served only in Development
/// and Testing. The frontend contract is regenerated from these files (Sacco-UI packages/api-client).
/// </summary>
public static class OpenApiSetup
{
    /// <summary>Document name → the surface group it holds (docs/13 §2: /openapi/staff-v1.json …).</summary>
    public static readonly IReadOnlyList<(string Document, string Group)> Documents =
        [("staff-v1", Surfaces.Staff), ("member-v1", Surfaces.Member), ("platform-v1", Surfaces.Platform)];

    /// <summary>Pattern of a money or rate string in the contract.</summary>
    public const string DecimalPattern = @"^-?\d+(\.\d+)?$";

    /// <summary>Registers the three documents.</summary>
    public static IServiceCollection AddSaccoOpenApi(this IServiceCollection services)
    {
        foreach (var (document, surface) in Documents)
        {
            services.AddOpenApi(document, options =>
            {
                // Strict: the default also puts endpoints without a group into every document.
                options.ShouldInclude = description => description.GroupName == surface;
                options.AddDocumentTransformer((openApi, _, _) =>
                {
                    openApi.Info.Title = $"SACCO {surface} API";
                    openApi.Info.Version = "v1";
                    return Task.CompletedTask;
                });
                options.AddSchemaTransformer((schema, context, _) =>
                {
                    var type = context.JsonTypeInfo.Type;
                    if (type == typeof(decimal) || type == typeof(decimal?))
                    {
                        schema.Type = type == typeof(decimal) ? JsonSchemaType.String : JsonSchemaType.String | JsonSchemaType.Null;
                        schema.Format = "decimal";
                        schema.Pattern = DecimalPattern;
                    }

                    return Task.CompletedTask;
                });
            });
        }

        return services;
    }

    /// <summary>Serves /openapi/{documentName}.json in Development and Testing only.</summary>
    public static WebApplication MapSaccoOpenApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();
        }

        return app;
    }
}
