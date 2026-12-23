using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sacco.Application.Common;
using Sacco.Infrastructure.Persistence.Interceptors;

namespace Sacco.Infrastructure.Persistence;

/// <summary>One place for the provider settings, so the app, the tests and design time agree.</summary>
public static class SaccoDbOptions
{
    /// <summary>PostgreSQL, snake_case names, migrations history in schema sacco.</summary>
    public static DbContextOptionsBuilder<SaccoDbContext> UseSacco(this DbContextOptionsBuilder<SaccoDbContext> builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", "sacco")).UseSnakeCaseNamingConvention();
        return builder;
    }

    /// <inheritdoc cref="UseSacco(DbContextOptionsBuilder{SaccoDbContext}, string)"/>
    public static DbContextOptionsBuilder<SaccoDbContext> UseSacco(this DbContextOptionsBuilder<SaccoDbContext> builder, NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseNpgsql(dataSource, n => n.MigrationsHistoryTable("__ef_migrations_history", "sacco")).UseSnakeCaseNamingConvention();
        return builder;
    }

    /// <summary>The tenant stamping and transaction interceptors for one tenant context.</summary>
    public static DbContextOptionsBuilder<SaccoDbContext> AddTenantInterceptors(this DbContextOptionsBuilder<SaccoDbContext> builder, ITenantContext tenant)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddInterceptors(new TenantStampingInterceptor(tenant), new TenantTransactionInterceptor(tenant));
        return builder;
    }
}
