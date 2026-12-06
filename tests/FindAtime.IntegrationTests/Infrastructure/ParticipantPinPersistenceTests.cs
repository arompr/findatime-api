using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

[Collection(PostgresCollection.Name)]
public class ParticipantPinPersistenceTests : IntegrationTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private const string FriendGuestId = "22222222-2222-2222-2222-222222222222";
    private const string PhoneGuestId = "44444444-4444-4444-4444-444444444444";

    private CreateEvent _createEvent = default!;
    private JoinEvent _joinEvent = default!;
    private EventRepository _repository = default!;
    private PasscodeHasher _hasher = default!;
    private DbContext _db = default!;

    public ParticipantPinPersistenceTests(PostgresFixture postgres) : base(postgres) { }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _createEvent = Scope.ServiceProvider.GetRequiredService<CreateEvent>();
        _joinEvent = Scope.ServiceProvider.GetRequiredService<JoinEvent>();
        _repository = Scope.ServiceProvider.GetRequiredService<EventRepository>();
        _hasher = Scope.ServiceProvider.GetRequiredService<PasscodeHasher>();
        _db = Scope.ServiceProvider.GetRequiredService<DbContext>();
    }

    private async Task<(string PublicId, Participant Friend)> EventWithFriend()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);
        await _joinEvent.Execute(created.PublicId, null, FriendGuestId, "Bob", "UTC");

        var @event = await _repository.GetByPublicId(created.PublicId);
        var friend = @event!.FindParticipantByGuest(GuestId.FromString(FriendGuestId))!;
        return (created.PublicId, friend);
    }

    private async Task<Event> Reload(string publicId)
    {
        _db.ChangeTracker.Clear();
        return (await _repository.GetByPublicId(publicId))!;
    }

    [Fact]
    public async Task PinHashLockoutStateAndLinks_ShouldRoundTrip()
    {
        var (publicId, friend) = await EventWithFriend();
        friend.SetPin(_hasher.Hash("4821"));
        friend.RecordFailedPinAttempt(Now);
        friend.LinkGuest(GuestId.FromString(PhoneGuestId), Now);
        friend.RecordFailedPinAttempt(Now);
        await _repository.Save((await _repository.GetByPublicId(publicId))!);

        var reloaded = (await Reload(publicId)).FindParticipantByGuest(GuestId.FromString(PhoneGuestId));

        Assert.NotNull(reloaded);
        Assert.Equal(friend.ParticipantId, reloaded.ParticipantId);
        Assert.True(_hasher.Verify("4821", reloaded.PinHash!));
        Assert.False(_hasher.Verify("4822", reloaded.PinHash!));
        Assert.Equal(1, reloaded.PinFailedAttempts);
        var link = Assert.Single(reloaded.LinkedGuests);
        Assert.Equal(Now, link.LinkedAt);
    }

    [Fact]
    public async Task PersistedRow_ShouldNotContainThePlainPin()
    {
        var (publicId, friend) = await EventWithFriend();
        friend.SetPin(_hasher.Hash("4821"));
        await _repository.Save((await _repository.GetByPublicId(publicId))!);

        var connection = (NpgsqlConnection)_db.Database.GetDbConnection();
        await using var command = new NpgsqlCommand(
            "SELECT length(pin_hash), length(pin_salt) FROM participants WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", Guid.Parse(friend.ParticipantId.Value));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(PasscodePolicy.HashBytes, reader.GetInt32(0));
        Assert.Equal(PasscodePolicy.SaltBytes, reader.GetInt32(1));
    }

    [Fact]
    public async Task NewParticipant_ShouldDefaultToNoPinAndNoLinks()
    {
        var (publicId, _) = await EventWithFriend();

        var friend = (await Reload(publicId)).FindParticipantByGuest(GuestId.FromString(FriendGuestId))!;

        Assert.False(friend.HasPin);
        Assert.Equal(0, friend.PinFailedAttempts);
        Assert.Equal(0, friend.PinLockoutCount);
        Assert.Null(friend.PinLockedUntil);
        Assert.Empty(friend.LinkedGuests);
    }

    [Fact]
    public async Task RemovingTheParticipant_ShouldDeleteItsLinks()
    {
        var (publicId, friend) = await EventWithFriend();
        friend.LinkGuest(GuestId.FromString(PhoneGuestId), Now);
        var @event = (await _repository.GetByPublicId(publicId))!;
        await _repository.Save(@event);

        @event.RemoveParticipant(GuestId.FromString(PhoneGuestId));
        await _repository.Save(@event);

        _db.ChangeTracker.Clear();
        Assert.Equal(0, await CountLinks());
    }

    [Fact]
    public async Task DeletingTheEvent_ShouldDeleteItsLinks()
    {
        var (publicId, friend) = await EventWithFriend();
        friend.LinkGuest(GuestId.FromString(PhoneGuestId), Now);
        var @event = (await _repository.GetByPublicId(publicId))!;
        await _repository.Save(@event);

        await _repository.Delete(@event);

        Assert.Equal(0, await CountLinks());
    }

    [Fact]
    public async Task LinkingTheSameGuestTwiceInOneEvent_ShouldViolateTheUniqueIndex()
    {
        var (publicId, friend) = await EventWithFriend();
        var @event = (await _repository.GetByPublicId(publicId))!;
        var organizer = @event.FindParticipant(@event.OrganizerParticipantId)!;
        friend.LinkGuest(GuestId.FromString(PhoneGuestId), Now);
        organizer.LinkGuest(GuestId.FromString(PhoneGuestId), Now);

        var exception = await Assert.ThrowsAsync<DuplicateRecordException>(() => _repository.Save(@event));

        var update = Assert.IsType<DbUpdateException>(exception.InnerException);
        var postgres = Assert.IsType<PostgresException>(update.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
    }

    private async Task<long> CountLinks()
    {
        var connection = (NpgsqlConnection)_db.Database.GetDbConnection();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM participant_guests", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
