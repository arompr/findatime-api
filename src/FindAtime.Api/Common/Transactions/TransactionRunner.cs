public class TransactionRunner
{
    private readonly DbContext _dbContext;

    public TransactionRunner(DbContext dbContext)
    {
        this._dbContext = dbContext;
    }

    public async Task<T> Run<T>(Func<Task<T>> work, IReadOnlyCollection<Type> commitOn)
    {
        if (this._dbContext.Database.CurrentTransaction is not null)
            return await work();

        await using var transaction = await this._dbContext.Database.BeginTransactionAsync();
        T result;
        try
        {
            result = await work();
        }
        catch (Exception ex) when (commitOn.Any(type => type.IsInstanceOfType(ex)))
        {
            await transaction.CommitAsync();
            throw;
        }

        await transaction.CommitAsync();
        return result;
    }
}
