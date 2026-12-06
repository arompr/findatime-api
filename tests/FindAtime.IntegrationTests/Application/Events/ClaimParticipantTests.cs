using Microsoft.Extensions.DependencyInjection;

[Collection(PostgresCollection.Name)]
public class ClaimParticipantTests : IntegrationTest
{
    private const string AnnaGuestId = "22222222-2222-2222-2222-222222222222";
    private const string BenGuestId = "33333333-3333-3333-3333-333333333333";
    private const string PhoneGuestId = "44444444-4444-4444-4444-444444444444";
    private const string AnnaPin = "4821";

    private static readonly Guid AnnaGuid = Guid.Parse(AnnaGuestId);
    private static readonly Guid BenGuid = Guid.Parse(BenGuestId);
    private static readonly Guid PhoneGuid = Guid.Parse(PhoneGuestId);

    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));

    private CreateEvent _createEvent = default!;
    private JoinEvent _joinEvent = default!;
    private ClaimParticipant _claimParticipant = default!;
    private GetMyParticipant _getMyParticipant = default!;
    private SetAvailability _setAvailability = default!;
    private GetParticipantAvailability _getParticipantAvailability = default!;
    private UpdateEventParams _updateEventParams = default!;
    private DeleteEvent _deleteEvent = default!;
    private ReadEventService _readEventService = default!;
    private EventRepository _repository = default!;
    private DbContext _db = default!;

    public ClaimParticipantTests(PostgresFixture postgres) : base(postgres) { }

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_clock);
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var services = Scope.ServiceProvider;
        _createEvent = services.GetRequiredService<CreateEvent>();
        _joinEvent = services.GetRequiredService<JoinEvent>();
        _claimParticipant = services.GetRequiredService<ClaimParticipant>();
        _getMyParticipant = services.GetRequiredService<GetMyParticipant>();
        _setAvailability = services.GetRequiredService<SetAvailability>();
        _getParticipantAvailability = services.GetRequiredService<GetParticipantAvailability>();
        _updateEventParams = services.GetRequiredService<UpdateEventParams>();
        _deleteEvent = services.GetRequiredService<DeleteEvent>();
        _readEventService = services.GetRequiredService<ReadEventService>();
        _repository = services.GetRequiredService<EventRepository>();
        _db = services.GetRequiredService<DbContext>();
    }

    private async Task<(string PublicId, string? Passcode, Guid Anna, Guid Ben)> EventWithAnnaAndBen(bool isPasscodeProtected = false)
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, isPasscodeProtected, organizerPin: "9999");
        var anna = await _joinEvent.Execute(created.PublicId, created.Passcode, AnnaGuestId, "Anna", "UTC", AnnaPin);
        var ben = await _joinEvent.Execute(created.PublicId, created.Passcode, BenGuestId, "Ben", "UTC");
        _db.ChangeTracker.Clear();
        return (created.PublicId, created.Passcode, Guid.Parse(anna.ParticipantId), Guid.Parse(ben.ParticipantId));
    }

    private Task<ClaimParticipantResponse> Claim(string publicId, Guid participantId, string pin, Guid? guestId = null, string? passcode = null)
    {
        _db.ChangeTracker.Clear();
        return _claimParticipant.Execute(publicId, participantId, guestId ?? PhoneGuid, pin, passcode);
    }

    private async Task<Participant> Reload(string publicId, Guid participantId)
    {
        _db.ChangeTracker.Clear();
        var @event = (await _repository.GetByPublicId(publicId))!;
        return @event.FindParticipant(ParticipantId.FromString(participantId.ToString()))!;
    }

    private async Task FailTimes(string publicId, Guid participantId, int times)
    {
        for (var i = 0; i < times; i++)
            await Assert.ThrowsAsync<InvalidPinException>(() => Claim(publicId, participantId, "0000"));
    }

    [Fact]
    public async Task Claim_WithTheRightPin_ShouldLinkThePhoneAndKeepTheLaptop()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();
        var start = new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

        var response = await Claim(publicId, anna, AnnaPin);

        Assert.Equal(anna.ToString(), response.ParticipantId);
        Assert.Equal("Anna", response.Name);
        Assert.Equal(anna.ToString(), (await _getMyParticipant.Execute(publicId, PhoneGuid)).ParticipantId);
        Assert.Equal(anna.ToString(), (await _getMyParticipant.Execute(publicId, AnnaGuid)).ParticipantId);

        _db.ChangeTracker.Clear();
        await _setAvailability.Execute(publicId, anna, PhoneGuid, [(start, start.AddHours(1))]);
        _db.ChangeTracker.Clear();
        await _setAvailability.Execute(publicId, anna, AnnaGuid, [(start, start.AddHours(2))]);
        var fromPhone = await _getParticipantAvailability.Execute(publicId, anna, PhoneGuid);
        Assert.Equal(start.AddHours(2), Assert.Single(fromPhone.Ranges).End);
    }

    [Fact]
    public async Task Claim_OfTheOrganizer_ShouldGrantOrganizerRights()
    {
        var (publicId, _, _, _) = await EventWithAnnaAndBen();
        var @event = (await _repository.GetByPublicId(publicId))!;

        await Claim(publicId, Guid.Parse(@event.OrganizerParticipantId.Value), "9999");

        Assert.True(Assert.Single(await _readEventService.SearchEvents(PhoneGuid)).IsOrganizer);
        _db.ChangeTracker.Clear();
        await _updateEventParams.Execute(publicId, PhoneGuid, "Europe/Paris", 60, 8, 20);
        _db.ChangeTracker.Clear();
        await _deleteEvent.Execute(publicId, PhoneGuid);
        Assert.Null(await _readEventService.GetEventByPublicId(publicId));
    }

    [Fact]
    public async Task Claim_OfAParticipantWithoutPin_ShouldBeRefused()
    {
        var (publicId, _, _, ben) = await EventWithAnnaAndBen();

        await Assert.ThrowsAsync<PinNotSetException>(() => Claim(publicId, ben, "1234"));

        Assert.Empty((await Reload(publicId, ben)).LinkedGuests);
    }

    [Fact]
    public async Task Claim_WithAWrongPin_ShouldPersistTheFailedAttemptAndLinkNothing()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();

        await Assert.ThrowsAsync<InvalidPinException>(() => Claim(publicId, anna, "0000"));

        var reloaded = await Reload(publicId, anna);
        Assert.Equal(1, reloaded.PinFailedAttempts);
        Assert.Empty(reloaded.LinkedGuests);
    }

    [Fact]
    public async Task Claim_AfterFiveWrongPins_ShouldBeLockedEvenWithTheRightPin()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();
        await FailTimes(publicId, anna, 5);

        await Assert.ThrowsAsync<PinLockedException>(() => Claim(publicId, anna, AnnaPin));

        _clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<PinLockedException>(() => Claim(publicId, anna, AnnaPin));
    }

    [Fact]
    public async Task Claim_AfterTheLockoutExpires_ShouldSucceedAndResetTheCounters()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();
        await FailTimes(publicId, anna, 5);
        _clock.Advance(TimeSpan.FromMinutes(15));

        await Claim(publicId, anna, AnnaPin);

        var reloaded = await Reload(publicId, anna);
        Assert.Equal(0, reloaded.PinFailedAttempts);
        Assert.Equal(0, reloaded.PinLockoutCount);
        Assert.Null(reloaded.PinLockedUntil);
        Assert.Single(reloaded.LinkedGuests);
    }

    [Fact]
    public async Task Claim_SecondLockout_ShouldLastThirtyMinutes()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();
        await FailTimes(publicId, anna, 5);
        _clock.Advance(TimeSpan.FromMinutes(15));
        await FailTimes(publicId, anna, 5);

        _clock.Advance(TimeSpan.FromMinutes(29));
        await Assert.ThrowsAsync<PinLockedException>(() => Claim(publicId, anna, AnnaPin));

        _clock.Advance(TimeSpan.FromMinutes(1));
        await Claim(publicId, anna, AnnaPin);
    }

    [Fact]
    public async Task Claim_ByAGuestThatIsAnotherParticipant_ShouldBeRefused()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();

        await Assert.ThrowsAsync<ParticipantAlreadyJoinedException>(() => Claim(publicId, anna, AnnaPin, BenGuid));

        Assert.Empty((await Reload(publicId, anna)).LinkedGuests);
    }

    [Fact]
    public async Task Claim_ByAGuestLinkedToAnotherParticipant_ShouldBeRefused()
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();
        var @event = (await _repository.GetByPublicId(publicId))!;
        await Claim(publicId, Guid.Parse(@event.OrganizerParticipantId.Value), "9999");

        await Assert.ThrowsAsync<ParticipantAlreadyJoinedException>(() => Claim(publicId, anna, AnnaPin));
    }

    [Theory]
    [InlineData(AnnaGuestId)]
    [InlineData(PhoneGuestId)]
    public async Task Claim_ByAGuestThatAlreadyOwnsTheParticipant_ShouldSucceedWithoutCheckingThePin(string guestId)
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen();
        await Claim(publicId, anna, AnnaPin);

        var response = await Claim(publicId, anna, "0000", Guid.Parse(guestId));

        Assert.Equal(anna.ToString(), response.ParticipantId);
        var reloaded = await Reload(publicId, anna);
        Assert.Equal(0, reloaded.PinFailedAttempts);
        Assert.Single(reloaded.LinkedGuests);
    }

    [Fact]
    public async Task Claim_OfAnUnknownEvent_ShouldThrowEventNotFound()
    {
        await Assert.ThrowsAsync<EventNotFoundException>(() => Claim("nonexistent1", Guid.NewGuid(), AnnaPin));
    }

    [Fact]
    public async Task Claim_OfAParticipantFromAnotherEvent_ShouldThrowParticipantNotFound()
    {
        var (_, _, anna, _) = await EventWithAnnaAndBen();
        var other = await _createEvent.Execute("Other", TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);

        await Assert.ThrowsAsync<ParticipantNotFoundException>(() => Claim(other.PublicId, anna, AnnaPin));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("WRONG6")]
    public async Task Claim_OnAProtectedEvent_ShouldRequireTheRightPasscode(string? passcode)
    {
        var (publicId, _, anna, _) = await EventWithAnnaAndBen(isPasscodeProtected: true);

        await Assert.ThrowsAsync<InvalidPasscodeException>(() => Claim(publicId, anna, AnnaPin, passcode: passcode));

        Assert.Equal(0, (await Reload(publicId, anna)).PinFailedAttempts);
    }

    [Fact]
    public async Task Claim_OnAProtectedEvent_ShouldSucceedWithTheRightPasscode()
    {
        var (publicId, passcode, anna, _) = await EventWithAnnaAndBen(isPasscodeProtected: true);

        var response = await Claim(publicId, anna, AnnaPin, passcode: passcode);

        Assert.Equal(anna.ToString(), response.ParticipantId);
    }
}
