using Microsoft.Extensions.DependencyInjection;

[Collection(PostgresCollection.Name)]
public class JoinEventTests : IntegrationTest
{
    private CreateEvent _createEvent = default!;
    private JoinEvent _joinEvent = default!;
    private EventRepository _repository = default!;

    public JoinEventTests(PostgresFixture postgres) : base(postgres) { }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _createEvent = Scope.ServiceProvider.GetRequiredService<CreateEvent>();
        _joinEvent = Scope.ServiceProvider.GetRequiredService<JoinEvent>();
        _repository = Scope.ServiceProvider.GetRequiredService<EventRepository>();
    }

    private const string FriendGuestId = "22222222-2222-2222-2222-222222222222";
    private const string FriendName = "Bob";
    private const string FriendTimezone = "Europe/Berlin";

    [Fact]
    public async Task Execute_ShouldJoinNewParticipant()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        var response = await _joinEvent.Execute(
            created.PublicId, created.Passcode, FriendGuestId, FriendName, FriendTimezone);

        Assert.Equal(FriendName, response.Name);

        var persisted = await _repository.GetByPublicId(created.PublicId);
        Assert.NotNull(persisted);
        Assert.Equal(2, persisted.Participants.Count);
        var friend = persisted.Participants.Single(p => p.GuestId.Value == FriendGuestId);
        Assert.Equal(FriendTimezone, friend.Timezone);
    }

    [Fact]
    public async Task Execute_ShouldJoinUnprotectedEventWithoutPasscode()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);

        var response = await _joinEvent.Execute(
            created.PublicId, null, FriendGuestId, FriendName, FriendTimezone);

        Assert.Equal(FriendName, response.Name);

        var persisted = await _repository.GetByPublicId(created.PublicId);
        Assert.NotNull(persisted);
        Assert.Equal(2, persisted.Participants.Count);
    }

    [Fact]
    public async Task Execute_ShouldThrowForWrongPasscode()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await Assert.ThrowsAsync<InvalidPasscodeException>(() => _joinEvent.Execute(
            created.PublicId, "WRONG6", FriendGuestId, FriendName, FriendTimezone));
    }

    [Fact]
    public async Task Execute_ShouldThrowForMissingPasscodeOnProtectedEvent()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await Assert.ThrowsAsync<InvalidPasscodeException>(() => _joinEvent.Execute(
            created.PublicId, null, FriendGuestId, FriendName, FriendTimezone));
    }

    [Fact]
    public async Task Execute_ShouldThrowForUnknownTimezone()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await Assert.ThrowsAsync<InvalidTimezoneException>(() => _joinEvent.Execute(
            created.PublicId, created.Passcode, FriendGuestId, FriendName, "Not/A_Timezone"));
    }

    [Fact]
    public async Task Execute_ShouldThrowWhenRejoiningWithSameName()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await _joinEvent.Execute(created.PublicId, created.Passcode, FriendGuestId, FriendName, FriendTimezone);

        await Assert.ThrowsAsync<ParticipantAlreadyJoinedException>(() => _joinEvent.Execute(
            created.PublicId, created.Passcode, FriendGuestId, FriendName, FriendTimezone));

        var persisted = await _repository.GetByPublicId(created.PublicId);
        Assert.Equal(2, persisted!.Participants.Count);
    }

    [Fact]
    public async Task Execute_ShouldThrowWhenRejoiningWithDifferentName()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await _joinEvent.Execute(created.PublicId, created.Passcode, FriendGuestId, FriendName, FriendTimezone);

        await Assert.ThrowsAsync<ParticipantAlreadyJoinedException>(() => _joinEvent.Execute(
            created.PublicId, created.Passcode, FriendGuestId, "Robert", FriendTimezone));
    }

    [Fact]
    public async Task Execute_ShouldThrowWhenOrganizerTriesToJoin()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await Assert.ThrowsAsync<ParticipantAlreadyJoinedException>(() => _joinEvent.Execute(
            created.PublicId, created.Passcode, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, FriendTimezone));

        var persisted = await _repository.GetByPublicId(created.PublicId);
        Assert.Single(persisted!.Participants);
    }

    [Fact]
    public async Task Execute_ShouldThrowForUnknownEvent()
    {
        await Assert.ThrowsAsync<EventNotFoundException>(() => _joinEvent.Execute(
            "nonexistent1", "ABC234", FriendGuestId, FriendName, FriendTimezone));
    }

    [Fact]
    public async Task Execute_WithoutPin_ShouldCreateAParticipantWithoutPin()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);

        await _joinEvent.Execute(created.PublicId, null, FriendGuestId, FriendName, FriendTimezone);

        var persisted = await _repository.GetByPublicId(created.PublicId);
        var friend = persisted!.Participants.Single(p => p.GuestId.Value == FriendGuestId);
        Assert.False(friend.HasPin);
    }

    [Fact]
    public async Task Execute_WithPin_ShouldStoreAVerifiableHash()
    {
        var hasher = Scope.ServiceProvider.GetRequiredService<PasscodeHasher>();
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);

        await _joinEvent.Execute(created.PublicId, null, FriendGuestId, FriendName, FriendTimezone, "4821");

        var persisted = await _repository.GetByPublicId(created.PublicId);
        var friend = persisted!.Participants.Single(p => p.GuestId.Value == FriendGuestId);
        Assert.True(friend.HasPin);
        Assert.True(hasher.Verify("4821", friend.PinHash!));
        Assert.False(hasher.Verify("4822", friend.PinHash!));
    }
}
