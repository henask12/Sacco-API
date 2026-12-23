namespace Sacco.Application.Common;

/// <summary>Runs work in one explicit database transaction (every unit of work, reads included — docs/04 §4.1).</summary>
public interface IUnitOfWork
{
    /// <summary>Begins a transaction (or joins the current one), runs <paramref name="work"/>, commits; rolls back on exception.</summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
