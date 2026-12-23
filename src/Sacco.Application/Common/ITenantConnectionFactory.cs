using System.Data.Common;

namespace Sacco.Application.Common;

/// <summary>Opens a raw SQL connection for the current tenant (reports, bulk posting). Same guarantee as EF: one transaction, tenant set inside it.</summary>
public interface ITenantConnectionFactory
{
    /// <summary>Opens a connection from the app pool, begins a transaction and sets <c>app.tenant_id</c> for it.</summary>
    Task<ITenantConnection> OpenAsync(CancellationToken cancellationToken);
}

/// <summary>A connection inside its tenant transaction. Disposing without <see cref="CommitAsync"/> rolls back.</summary>
public interface ITenantConnection : IAsyncDisposable
{
    /// <summary>The open connection.</summary>
    DbConnection Connection { get; }

    /// <summary>The transaction every command must use.</summary>
    DbTransaction Transaction { get; }

    /// <summary>Commits the transaction; the tenant setting ends with it.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}
