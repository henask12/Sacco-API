namespace Sacco.Application.Common;

/// <summary>Runs work in one explicit database transaction (every unit of work, reads included — docs/04 §4.1).</summary>
public interface IUnitOfWork
{
    /// <summary>Begins a transaction (or joins the current one), runs <paramref name="work"/>, commits; rolls back on exception.</summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// As above, but commits only when <paramref name="commitWhen"/> accepts the result and rolls back otherwise
    /// (a returned refusal must not keep its changes). When it joins an outer transaction, the outer unit decides.
    /// </summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, Func<T, bool> commitWhen, CancellationToken cancellationToken);
}
