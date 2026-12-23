using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace Sacco.Api.Hosting;

/// <summary>
/// Brotli, then gzip, at the fastest level, for JSON and ProblemDetails — slow mobile links matter more than CPU here
/// (docs/13 §8). Responses carrying secrets that echo caller input (token endpoints, Phase 1A) must opt out (BREACH).
/// </summary>
public static class CompressionSetup
{
    /// <summary>Registers response compression.</summary>
    public static IServiceCollection AddSaccoCompression(this IServiceCollection services)
    {
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/problem+json"]);
        });
        services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        return services;
    }
}
