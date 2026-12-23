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
        services.AddSingleton(_ => NpgsqlDataSource.Create(appConnectionString));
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
