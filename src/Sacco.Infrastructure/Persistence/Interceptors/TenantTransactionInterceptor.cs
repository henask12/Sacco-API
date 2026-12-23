using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Sacco.Application.Common;

namespace Sacco.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Sets <c>app.tenant_id</c> for the transaction only (<c>set_config(..., true)</c>) straight after every BEGIN,
/// sync and async, so the value ends at commit or rollback and never travels with a pooled connection (docs/04 §4.1).
/// </summary>
public sealed class TenantTransactionInterceptor(ITenantContext tenant) : DbTransactionInterceptor
{
    internal const string SetTenantSql = "SELECT set_config('app.tenant_id', @tenant, true)";

    /// <inheritdoc />
    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        using var command = CreateCommand(connection, result, tenant.TenantId);
        command.ExecuteScalar();
        return result;
    }

    /// <inheritdoc />
    public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection, result, tenant.TenantId);
        await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    internal static DbCommand CreateCommand(DbConnection connection, DbTransaction transaction, Guid? tenantId)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SetTenantSql;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenant";
        parameter.Value = tenantId?.ToString() ?? string.Empty;
        command.Parameters.Add(parameter);
        return command;
    }
}
