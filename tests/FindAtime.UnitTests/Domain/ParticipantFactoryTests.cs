namespace FindAtime.UnitTests.Domain;

public class ParticipantFactoryTests
{
    private readonly ParticipantFactory _factory = new();

    [Fact]
    public void CreateParticipant_ShouldSetGuestId()
    {
        var eventId = EventId.FromString("event-1");

        var participant = _factory.CreateParticipant("test-uuid", "Alice", eventId);

        Assert.Equal("test-uuid", participant.GuestId.Value);
    }

    [Fact]
    public void CreateParticipant_ShouldSetName()
    {
        var eventId = EventId.FromString("event-1");

        var participant = _factory.CreateParticipant("test-uuid", "Alice", eventId);

        Assert.Equal("Alice", participant.Name);
    }

    [Fact]
    public void CreateParticipant_ShouldSetEventId()
    {
        var eventId = EventId.FromString("event-1");

        var participant = _factory.CreateParticipant("test-uuid", "Alice", eventId);

        Assert.Equal(eventId, participant.EventId);
    }

    [Fact]
    public void CreateParticipant_ShouldGenerateParticipantId()
    {
        var eventId = EventId.FromString("event-1");

        var participant = _factory.CreateParticipant("test-uuid", "Alice", eventId);

        Assert.False(string.IsNullOrEmpty(participant.ParticipantId.Value));
    }

    [Fact]
    public void CreateParticipant_ShouldRecordTimezone()
    {
        var eventId = EventId.FromString("event-1");

        var participant = _factory.CreateParticipant("test-uuid", "Alice", eventId, "Europe/Berlin");

        Assert.Equal("Europe/Berlin", participant.Timezone);
    }

    [Fact]
    public void CreateParticipant_ShouldDefaultTimezoneToNull()
    {
        var eventId = EventId.FromString("event-1");

        var participant = _factory.CreateParticipant("test-uuid", "Alice", eventId);

        Assert.Null(participant.Timezone);
    }

    [Fact]
    public void CreateParticipant_ShouldHaveNoPinByDefault()
    {
        var participant = _factory.CreateParticipant("test-uuid", "Alice", EventId.FromString("event-1"));

        Assert.False(participant.HasPin);
    }

    [Fact]
    public void CreateParticipant_ShouldSetPinWhenGiven()
    {
        var pin = PasscodeHash.FromBytes([1, 2], [3, 4]);

        var participant = _factory.CreateParticipant("test-uuid", "Alice", EventId.FromString("event-1"), pin: pin);

        Assert.Equal(pin, participant.PinHash);
    }
}
