using Microsoft.Extensions.DependencyInjection;
using Npgsql;

[Collection(PostgresCollection.Name)]
public class ClaimParticipantConcurrencyTests : IAsyncLifetime
{
    private const string AnnaPin = "4821";
    private const string OrganizerPin = "9999";

    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgresFixture _postgres;
    private readonly ManualTimeProvider _clock = new(Now);
    private readonly Guid _organizerGuid = Guid.NewGuid();
    private readonly Guid _annaGuid = Guid.NewGuid();
    private readonly Guid _phoneGuid = Guid.NewGuid();
    private ServiceProvider _provider = default!;
    private string _publicId = default!;
    private Guid _anna;
    private Guid _organizer;

    public ClaimParticipantConcurrencyTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddFindAtimeServices(_postgres.ConnectionString);
        _provider = services.BuildServiceProvider();

        var created = await InScope<CreateEvent, CreateEventResponse>(s => s.Execute(
            TestEvents.Name, _organizerGuid.ToString(), TestEvents.OrganizerName, false, organizerPin: OrganizerPin));
        var anna = await InScope<JoinEvent, JoinEventResponse>(s => s.Execute(
            created.PublicId, null, _annaGuid.ToString(), "Anna", "UTC", AnnaPin));

        _publicId = created.PublicId;
        _anna = Guid.Parse(anna.ParticipantId);
        _organizer = Guid.Parse((await LoadEvent()).OrganizerParticipantId.Value);
    }

    public async Task DisposeAsync()
    {
        await InScope<DeleteEvent, bool>(async s =>
        {
            await s.Execute(_publicId, _organizerGuid);
            return true;
        });
        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task Claim_WithTenParallelWrongPins_ShouldCountEveryAttemptAndLockAfterFive()
    {
        var attempts = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => CaptureClaim(_anna, "0000")))
            .ToArray();
        var outcomes = await Task.WhenAll(attempts);

        Assert.Equal(5, outcomes.Count(e => e is InvalidPinException));
        Assert.Equal(5, outcomes.Count(e => e is PinLockedException));

        var anna = (await LoadEvent()).FindParticipant(ParticipantId.FromString(_anna.ToString()))!;
        Assert.Equal(0, anna.PinFailedAttempts);
        Assert.Equal(1, anna.PinLockoutCount);
        Assert.Equal(Now + ParticipantPinPolicy.BaseLockout, anna.PinLockedUntil);
        Assert.Empty(anna.LinkedGuests);

        Assert.IsType<PinLockedException>(await CaptureClaim(_anna, AnnaPin));
    }

    [Fact]
    public async Task Claim_WhenTheGuestIsLinkedElsewhereWhileWaiting_ShouldThrowParticipantAlreadyJoined()
    {
        await using var connection = new NpgsqlConnection(_postgres.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await Execute(connection, "SELECT 1 FROM participants WHERE id = @anna FOR UPDATE", ("anna", _anna));

        var claim = Task.Run(() => CaptureClaim(_anna, AnnaPin));
        await WaitUntilAClaimIsBlocked(connection);

        await Execute(
            connection,
            "INSERT INTO participant_guests (participant_id, guest_id, event_id, linked_at) "
            + "SELECT @organizer, @phone, event_id, now() FROM participants WHERE id = @organizer",
            ("organizer", _organizer),
            ("phone", _phoneGuid));
        await transaction.CommitAsync();

        Assert.IsType<ParticipantAlreadyJoinedException>(await claim);
        var anna = (await LoadEvent()).FindParticipant(ParticipantId.FromString(_anna.ToString()))!;
        Assert.Empty(anna.LinkedGuests);
    }

    private async Task<Exception?> CaptureClaim(Guid participantId, string pin)
    {
        try
        {
            await using var scope = _provider.CreateAsyncScope();
            var runner = scope.ServiceProvider.GetRequiredService<TransactionRunner>();
            var claim = scope.ServiceProvider.GetRequiredService<ClaimParticipant>();
            await runner.Run(
                () => claim.Execute(_publicId, participantId, _phoneGuid, pin, null),
                [typeof(InvalidPinException)]);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private async Task<TResult> InScope<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = _provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task<Event> LoadEvent() =>
        InScope<EventRepository, Event>(async r => (await r.GetByPublicId(_publicId))!);

    private static async Task WaitUntilAClaimIsBlocked(NpgsqlConnection connection)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND pid <> pg_backend_pid()",
                connection);
            if ((long)(await command.ExecuteScalarAsync())! > 0)
                return;
            await Task.Delay(20);
        }

        throw new TimeoutException("The claim never waited on the participant lock.");
    }

    private static async Task Execute(NpgsqlConnection connection, string sql, params (string Name, Guid Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }
}
