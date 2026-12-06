using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection(PostgresCollection.Name)]
public class LinkedGuestTests : IntegrationTest
{
    private const string FriendGuestId = "22222222-2222-2222-2222-222222222222";
    private const string FriendName = "Anna";
    private const string PhoneGuestId = "44444444-4444-4444-4444-444444444444";
    private const string OrganizerPhoneGuestId = "55555555-5555-5555-5555-555555555555";

    private static readonly Guid FriendGuid = Guid.Parse(FriendGuestId);
    private static readonly Guid PhoneGuid = Guid.Parse(PhoneGuestId);
    private static readonly Guid OrganizerPhoneGuid = Guid.Parse(OrganizerPhoneGuestId);

    private static readonly DateTimeOffset Start = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2026, 12, 10, 11, 0, 0, TimeSpan.Zero);

    private CreateEvent _createEvent = default!;
    private JoinEvent _joinEvent = default!;
    private LeaveEvent _leaveEvent = default!;
    private DeleteEvent _deleteEvent = default!;
    private UpdateEventParams _updateEventParams = default!;
    private SetAvailability _setAvailability = default!;
    private GetMyParticipant _getMyParticipant = default!;
    private GetEventAvailabilities _getEventAvailabilities = default!;
    private GetParticipantAvailability _getParticipantAvailability = default!;
    private ReadEventService _readEventService = default!;
    private EventRepository _repository = default!;
    private DbContext _db = default!;

    public LinkedGuestTests(PostgresFixture postgres) : base(postgres) { }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var services = Scope.ServiceProvider;
        _createEvent = services.GetRequiredService<CreateEvent>();
        _joinEvent = services.GetRequiredService<JoinEvent>();
        _leaveEvent = services.GetRequiredService<LeaveEvent>();
        _deleteEvent = services.GetRequiredService<DeleteEvent>();
        _updateEventParams = services.GetRequiredService<UpdateEventParams>();
        _setAvailability = services.GetRequiredService<SetAvailability>();
        _getMyParticipant = services.GetRequiredService<GetMyParticipant>();
        _getEventAvailabilities = services.GetRequiredService<GetEventAvailabilities>();
        _getParticipantAvailability = services.GetRequiredService<GetParticipantAvailability>();
        _readEventService = services.GetRequiredService<ReadEventService>();
        _repository = services.GetRequiredService<EventRepository>();
        _db = services.GetRequiredService<DbContext>();
    }

    private async Task<(string PublicId, string FriendParticipantId)> EventWithLinkedFriend()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);
        var joined = await _joinEvent.Execute(created.PublicId, null, FriendGuestId, FriendName, "UTC");
        await Link(created.PublicId, FriendGuestId, PhoneGuestId);
        return (created.PublicId, joined.ParticipantId);
    }

    private async Task Link(string publicId, string ownerGuestId, string newGuestId)
    {
        var @event = (await _repository.GetByPublicId(publicId))!;
        @event.FindParticipantByGuest(GuestId.FromString(ownerGuestId))!
            .LinkGuest(GuestId.FromString(newGuestId), DateTimeOffset.UtcNow);
        await _repository.Save(@event);
        _db.ChangeTracker.Clear();
    }

    [Theory]
    [InlineData(FriendGuestId)]
    [InlineData(PhoneGuestId)]
    public async Task GetMyParticipant_ShouldResolveTheParticipantForBothGuests(string guestId)
    {
        var (publicId, participantId) = await EventWithLinkedFriend();

        var result = await _getMyParticipant.Execute(publicId, Guid.Parse(guestId));

        Assert.Equal(participantId, result.ParticipantId);
        Assert.Equal(FriendName, result.Name);
    }

    [Theory]
    [InlineData(FriendGuestId)]
    [InlineData(PhoneGuestId)]
    public async Task SearchEvents_ShouldListTheEventAsNotOrganizerForBothGuests(string guestId)
    {
        var (publicId, _) = await EventWithLinkedFriend();

        var events = await _readEventService.SearchEvents(Guid.Parse(guestId));

        var summary = Assert.Single(events);
        Assert.Equal(publicId, summary.PublicId);
        Assert.False(summary.IsOrganizer);
    }

    [Theory]
    [InlineData(FriendGuestId)]
    [InlineData(PhoneGuestId)]
    public async Task SetAvailability_ShouldBeAllowedForBothGuests(string guestId)
    {
        var (publicId, participantId) = await EventWithLinkedFriend();

        var result = await _setAvailability.Execute(
            publicId, Guid.Parse(participantId), Guid.Parse(guestId), [(Start, End)]);

        Assert.Equal(participantId, result.ParticipantId);
        Assert.Single(result.Ranges);
    }

    [Fact]
    public async Task SetAvailability_FromThePhone_ShouldBeSeenFromTheLaptop()
    {
        var (publicId, participantId) = await EventWithLinkedFriend();

        await _setAvailability.Execute(publicId, Guid.Parse(participantId), PhoneGuid, [(Start, End)]);

        var fromLaptop = await _getParticipantAvailability.Execute(publicId, Guid.Parse(participantId), FriendGuid);
        var range = Assert.Single(fromLaptop.Ranges);
        Assert.Equal(Start, range.Start);
        Assert.Equal(End, range.End);
    }

    [Theory]
    [InlineData(FriendGuestId)]
    [InlineData(PhoneGuestId)]
    public async Task ReadingAvailabilities_ShouldBeAllowedForBothGuests(string guestId)
    {
        var (publicId, participantId) = await EventWithLinkedFriend();

        var all = await _getEventAvailabilities.Execute(publicId, Guid.Parse(guestId));
        var one = await _getParticipantAvailability.Execute(publicId, Guid.Parse(participantId), Guid.Parse(guestId));

        Assert.Equal(2, all.Participants.Count);
        Assert.Equal(participantId, one.ParticipantId);
    }

    [Theory]
    [InlineData(FriendGuestId)]
    [InlineData(PhoneGuestId)]
    public async Task Join_ShouldBeRejectedForBothGuests(string guestId)
    {
        var (publicId, _) = await EventWithLinkedFriend();

        await Assert.ThrowsAsync<ParticipantAlreadyJoinedException>(() =>
            _joinEvent.Execute(publicId, null, guestId, "Someone", "UTC"));
    }

    [Fact]
    public async Task Leave_FromThePhone_ShouldRemoveTheParticipantForBothGuests()
    {
        var (publicId, participantId) = await EventWithLinkedFriend();
        await _setAvailability.Execute(publicId, Guid.Parse(participantId), FriendGuid, [(Start, End)]);

        await _leaveEvent.Execute(publicId, PhoneGuestId);

        _db.ChangeTracker.Clear();
        var @event = (await _repository.GetByPublicId(publicId))!;
        Assert.Single(@event.Participants);
        await Assert.ThrowsAsync<ParticipantNotFoundException>(() => _getMyParticipant.Execute(publicId, FriendGuid));
        await Assert.ThrowsAsync<ParticipantNotFoundException>(() => _getMyParticipant.Execute(publicId, PhoneGuid));
        Assert.Empty(await _readEventService.SearchEvents(PhoneGuid));
        Assert.Equal(0, await _db.Availabilities.CountAsync());
    }

    [Fact]
    public async Task Leave_ShouldStillBeRefusedForALinkedOrganizer()
    {
        var (publicId, _) = await EventWithLinkedFriend();
        await Link(publicId, TestEvents.OrganizerGuestId, OrganizerPhoneGuestId);

        await Assert.ThrowsAsync<OrganizerCannotLeaveException>(() => _leaveEvent.Execute(publicId, OrganizerPhoneGuestId));
    }

    [Theory]
    [InlineData(TestEvents.OrganizerGuestId)]
    [InlineData(OrganizerPhoneGuestId)]
    public async Task OrganizerChecks_ShouldPassForBothOrganizerGuests(string guestId)
    {
        var (publicId, _) = await EventWithLinkedFriend();
        await Link(publicId, TestEvents.OrganizerGuestId, OrganizerPhoneGuestId);

        var summary = Assert.Single(await _readEventService.SearchEvents(Guid.Parse(guestId)));
        Assert.True(summary.IsOrganizer);

        var updated = await _updateEventParams.Execute(publicId, Guid.Parse(guestId), "Europe/Paris", 60, 8, 20);
        Assert.Equal("Europe/Paris", updated.Timezone);

        _db.ChangeTracker.Clear();
        await _deleteEvent.Execute(publicId, Guid.Parse(guestId));
        Assert.Null(await _readEventService.GetEventByPublicId(publicId));
    }

    [Fact]
    public async Task OrganizerChecks_ShouldStillRejectALinkedNonOrganizer()
    {
        var (publicId, _) = await EventWithLinkedFriend();

        await Assert.ThrowsAsync<ForbiddenException>(() => _updateEventParams.Execute(publicId, PhoneGuid, null, 30, 9, 21));
        await Assert.ThrowsAsync<ForbiddenException>(() => _deleteEvent.Execute(publicId, PhoneGuid));
    }

    [Fact]
    public async Task SetAvailability_ShouldRejectAGuestLinkedToAnotherParticipant()
    {
        var (publicId, _) = await EventWithLinkedFriend();
        var @event = (await _repository.GetByPublicId(publicId))!;

        await Assert.ThrowsAsync<ForbiddenException>(() => _setAvailability.Execute(
            publicId, Guid.Parse(@event.OrganizerParticipantId.Value), PhoneGuid, [(Start, End)]));
    }
}
