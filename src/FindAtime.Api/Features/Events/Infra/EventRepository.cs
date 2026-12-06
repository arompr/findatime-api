using System.Data.Common;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

public class EventRepository
{
    private DbContext _dbContext;

    public EventRepository(DbContext dbContext)
    {
        this._dbContext = dbContext;
    }

    public async Task Save(Event domainEvent)
    {
        if (this._dbContext.Entry(domainEvent).State == EntityState.Detached)
            this._dbContext.Events.Add(domainEvent);

        try
        {
            await this._dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DuplicateRecordException(ex);
        }
    }

    public async Task<ParticipantLock?> LockParticipant(Participant participant)
    {
        DatabaseFacade database = this._dbContext.Database;
        IDbContextTransaction? ownedTransaction = database.CurrentTransaction is null
            ? await database.BeginTransactionAsync()
            : null;

        try
        {
            DbConnection connection = database.GetDbConnection();
            await using DbCommand command = connection.CreateCommand();
            command.Transaction = database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = "SELECT 1 FROM participants WHERE id = @id FOR NO KEY UPDATE";
            command.Parameters.Add(new NpgsqlParameter("id", Guid.Parse(participant.ParticipantId.Value)));

            if (await command.ExecuteScalarAsync() is null)
            {
                if (ownedTransaction is not null)
                    await ownedTransaction.DisposeAsync();
                return null;
            }

            await this._dbContext.Entry(participant).ReloadAsync();
            return new ParticipantLock(ownedTransaction);
        }
        catch
        {
            if (ownedTransaction is not null)
                await ownedTransaction.DisposeAsync();
            throw;
        }
    }

    public async Task<Event?> GetById(Guid id)
    {
        List<Event> events = await this._dbContext.Events
            .Include(e => e.Participants)
            .Where(e => e.Id == EventId.FromString(id.ToString()))
            .ToListAsync();

        return events.SingleOrDefault();
    }

    public async Task<Event?> GetByPublicId(string publicId)
    {
        List<Event> events = await this._dbContext.Events
            .Include(e => e.Participants)
            .Where(e => e.PublicId == PublicId.FromString(publicId))
            .ToListAsync();

        return events.SingleOrDefault();
    }

    public async Task Delete(Event domainEvent)
    {
        this._dbContext.Events.Remove(domainEvent);
        await this._dbContext.SaveChangesAsync();
    }
}