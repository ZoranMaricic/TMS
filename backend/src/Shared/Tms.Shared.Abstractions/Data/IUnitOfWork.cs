namespace Tms.Shared.Abstractions.Data;

/// <summary>One connection + one transaction on the tenant database, shared by every module DbContext in the scope.</summary>
public interface IUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default);
    Task ExecuteAsync(Func<Task> action, CancellationToken cancellationToken = default);
    bool InTransaction { get; }
}
