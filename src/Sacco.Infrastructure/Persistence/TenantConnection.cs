using System.Data.Common;
using Sacco.Application.Common;

namespace Sacco.Infrastructure.Persistence;

/// <summary>Owns the connection and its transaction; disposing returns the connection to the pool after rolling back anything uncommitted.</summary>
internal sealed class TenantConnection(DbConnection connection, DbTransaction transaction) : ITenantConnection
{
    private bool committed;

    public DbConnection Connection => connection;

    public DbTransaction Transaction => transaction;

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        committed = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (!committed && transaction.Connection is not null)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
        }

        await transaction.DisposeAsync().ConfigureAwait(false);
        await connection.DisposeAsync().ConfigureAwait(false);
    }
}
