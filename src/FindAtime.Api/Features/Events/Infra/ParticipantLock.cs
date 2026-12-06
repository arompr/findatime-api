using Microsoft.EntityFrameworkCore.Storage;

public sealed class ParticipantLock : IAsyncDisposable
{
    private readonly IDbContextTransaction? _transaction;

    public ParticipantLock(IDbContextTransaction? transaction)
    {
        this._transaction = transaction;
    }

    public async Task Commit()
    {
        if (this._transaction is not null)
            await this._transaction.CommitAsync();
    }

    public ValueTask DisposeAsync() =>
        this._transaction?.DisposeAsync() ?? ValueTask.CompletedTask;
}
