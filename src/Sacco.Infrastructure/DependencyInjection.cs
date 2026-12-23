using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sacco.Application.Common;
using Sacco.Infrastructure.Persistence;
using Sacco.Infrastructure.Persistence.Interceptors;

namespace Sacco.Infrastructure;

/// <summary>Registers persistence for the API and the worker.</summary>
public static class DependencyInjection
{
    /// <summary>Data source (sacco_app), DbContext with the tenant interceptors, tenant context, unit of work and raw SQL connection factory.</summary>
    public static IServiceCollection AddSaccoPersistence(this IServiceCollection services, string appConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appConnectionString);
        return services.AddSaccoPersistence(_ => appConnectionString);
    }

    /// <summary>
    /// As above, with the connection string read when the data source is first needed — so the host can be built
    /// (tests, OpenAPI generation) before configuration is complete. A missing value fails on first use and in /health/ready.
    /// </summary>
    public static IServiceCollection AddSaccoPersistence(this IServiceCollection services, Func<IServiceProvider, string?> appConnectionString)
    {
        ArgumentNullException.ThrowIfNull(appConnectionString);
        services.AddSingleton(sp => NpgsqlDataSource.Create(appConnectionString(sp) is { Length: > 0 } connectionString
            ? connectionString
            : throw new InvalidOperationException("The sacco_app connection string (ConnectionStrings:SaccoApp) is not set.")));
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantStampingInterceptor>();
        services.AddScoped<TenantTransactionInterceptor>();
        services.AddDbContext<SaccoDbContext>((sp, options) => ((DbContextOptionsBuilder<SaccoDbContext>)options)
            .UseSacco(sp.GetRequiredService<NpgsqlDataSource>())
            .AddInterceptors(sp.GetRequiredService<TenantStampingInterceptor>(), sp.GetRequiredService<TenantTransactionInterceptor>()));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ITenantConnectionFactory, TenantConnectionFactory>();
        return services;
    }
}
