using Microsoft.Extensions.DependencyInjection;

[Collection(PostgresCollection.Name)]
public class ListEventParticipantsTests : IntegrationTest
{
    private CreateEvent _createEvent = default!;
    private JoinEvent _joinEvent = default!;
    private ListEventParticipants _listEventParticipants = default!;

    public ListEventParticipantsTests(PostgresFixture postgres) : base(postgres) { }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _createEvent = Scope.ServiceProvider.GetRequiredService<CreateEvent>();
        _joinEvent = Scope.ServiceProvider.GetRequiredService<JoinEvent>();
        _listEventParticipants = Scope.ServiceProvider.GetRequiredService<ListEventParticipants>();
    }

    [Fact]
    public async Task Execute_ShouldListEveryoneByNameWithOrganizerAndPinFlags()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, "Zoe", false, organizerPin: "1111");
        var ben = await _joinEvent.Execute(created.PublicId, null, "22222222-2222-2222-2222-222222222222", "Ben", "UTC");
        var anna = await _joinEvent.Execute(created.PublicId, null, "33333333-3333-3333-3333-333333333333", "Anna", "UTC", "4821");

        var participants = await _listEventParticipants.Execute(created.PublicId, null);

        Assert.Equal(["Anna", "Ben", "Zoe"], participants.Select(p => p.Name));
        Assert.Equal(new EventParticipantDto(anna.ParticipantId, "Anna", false, true), participants[0]);
        Assert.Equal(new EventParticipantDto(ben.ParticipantId, "Ben", false, false), participants[1]);
        Assert.True(participants[2].IsOrganizer);
        Assert.True(participants[2].HasPin);
    }

    [Fact]
    public async Task Execute_ShouldNotRequireTheCallerToHaveJoined()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, false);

        var participants = await _listEventParticipants.Execute(created.PublicId, null);

        Assert.Single(participants);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("WRONG6")]
    public async Task Execute_OnAProtectedEvent_ShouldRequireTheRightPasscode(string? passcode)
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        await Assert.ThrowsAsync<InvalidPasscodeException>(() => _listEventParticipants.Execute(created.PublicId, passcode));
    }

    [Fact]
    public async Task Execute_OnAProtectedEvent_ShouldListWithTheRightPasscode()
    {
        var created = await _createEvent.Execute(
            TestEvents.Name, TestEvents.OrganizerGuestId, TestEvents.OrganizerName, true);

        var participants = await _listEventParticipants.Execute(created.PublicId, created.Passcode);

        Assert.Single(participants);
    }

    [Fact]
    public async Task Execute_ShouldThrowForAnUnknownEvent()
    {
        await Assert.ThrowsAsync<EventNotFoundException>(() => _listEventParticipants.Execute("nonexistent1", null));
    }
}
