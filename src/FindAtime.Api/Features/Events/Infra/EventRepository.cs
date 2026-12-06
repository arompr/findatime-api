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

    public async Task<bool> LockParticipant(Participant participant)
    {
        DatabaseFacade database = this._dbContext.Database;
        IDbContextTransaction transaction = database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "LockParticipant must run inside a transaction: mark the endpoint .WithTransaction(...) or use TransactionRunner.");

        DbConnection connection = database.GetDbConnection();
        await using DbCommand command = connection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = "SELECT 1 FROM participants WHERE id = @id FOR NO KEY UPDATE";
        command.Parameters.Add(new NpgsqlParameter("id", Guid.Parse(participant.ParticipantId.Value)));

        if (await command.ExecuteScalarAsync() is null)
            return false;

        await this._dbContext.Entry(participant).ReloadAsync();
        return true;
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