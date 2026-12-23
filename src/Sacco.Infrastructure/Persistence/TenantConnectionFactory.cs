using Npgsql;
using Sacco.Application.Common;
using Sacco.Infrastructure.Persistence.Interceptors;

namespace Sacco.Infrastructure.Persistence;

/// <summary>Raw SQL connections from the sacco_app data source, inside a tenant transaction (docs/04 §4.1).</summary>
public sealed class TenantConnectionFactory(NpgsqlDataSource dataSource, ITenantContext tenant) : ITenantConnectionFactory
{
    /// <inheritdoc />
    public async Task<ITenantConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId ?? throw new TenantMismatchException("No tenant in context");
        var connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (var command = TenantTransactionInterceptor.CreateCommand(connection, transaction, tenantId))
            {
                await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }

            return new TenantConnection(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
