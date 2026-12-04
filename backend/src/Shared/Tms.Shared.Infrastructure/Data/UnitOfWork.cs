using Tms.Shared.Abstractions.Data;

namespace Tms.Shared.Infrastructure.Data;

public sealed class UnitOfWork(TenantDbSession session) : IUnitOfWork
{
    public bool InTransaction => session.Transaction is not null;

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
    {
        if (session.Transaction is not null) return await action();
        await session.BeginAsync(cancellationToken);
        try
        {
            var result = await action();
            await session.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await session.RollbackAsync();
            throw;
        }
    }

    public Task ExecuteAsync(Func<Task> action, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () => { await action(); return true; }, cancellationToken);
}
