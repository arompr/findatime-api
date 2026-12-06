namespace FindAtime.UnitTests.Domain;

public class EventTests
{
    [Fact]
    public void Create_ShouldSetIdAndNameAndPublicId()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var participantId = ParticipantId.FromString("p-1");
        var participant = new Participant(
            participantId,
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );

        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            participant,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        Assert.Equal(id, @event.Id);
        Assert.Equal("Team Meeting", @event.Name);
        Assert.Equal(publicId, @event.PublicId);
    }

    [Fact]
    public void Create_ShouldSetOrganizerParticipantId()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var participantId = ParticipantId.FromString("p-1");
        var participant = new Participant(
            participantId,
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );

        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            participant,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        Assert.Equal(participantId, @event.OrganizerParticipantId);
    }

    [Fact]
    public void Create_ShouldAddOrganizerAsFirstParticipant()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var participantId = ParticipantId.FromString("p-1");
        var participant = new Participant(
            participantId,
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );

        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            participant,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        Participant organizer = Assert.Single(@event.Participants);
        Assert.Same(participant, organizer);
    }

    [Fact]
    public void Create_ShouldSetParticipantEventId()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var participantId = ParticipantId.FromString("p-1");
        var participant = new Participant(
            participantId,
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );

        Event.Create(id, publicId, "Team Meeting", participant, PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6]));

        Assert.Equal(id, participant.EventId);
    }

    [Fact]
    public void AddParticipant_ShouldAddParticipantToList()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var organizerId = ParticipantId.FromString("p-1");
        var organizer = new Participant(organizerId, GuestId.FromString("uuid-1"), "Alice", EventId.FromString("temp"));
        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            organizer,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        var newParticipant = new Participant(
            ParticipantId.FromString("p-2"),
            GuestId.FromString("uuid-2"),
            "Bob",
            EventId.FromString("temp")
        );
        @event.AddParticipant(newParticipant);

        Assert.Equal(2, @event.Participants.Count);
        Assert.Contains(newParticipant, @event.Participants);
    }

    [Fact]
    public void AddParticipant_ShouldSetParticipantEventId()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var organizerId = ParticipantId.FromString("p-1");
        var organizer = new Participant(organizerId, GuestId.FromString("uuid-1"), "Alice", EventId.FromString("temp"));
        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            organizer,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        var newParticipant = new Participant(
            ParticipantId.FromString("p-2"),
            GuestId.FromString("uuid-2"),
            "Bob",
            EventId.FromString("temp")
        );
        @event.AddParticipant(newParticipant);

        Assert.Equal(id, newParticipant.EventId);
    }

    [Fact]
    public void RemoveParticipant_ShouldRemoveMatchingParticipantAndReturnTrue()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var organizer = new Participant(
            ParticipantId.FromString("p-1"),
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );
        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            organizer,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        var friend = new Participant(
            ParticipantId.FromString("p-2"),
            GuestId.FromString("uuid-2"),
            "Bob",
            EventId.FromString("temp")
        );
        @event.AddParticipant(friend);

        bool removed = @event.RemoveParticipant(GuestId.FromString("uuid-2"));

        Assert.True(removed);
        Assert.DoesNotContain(friend, @event.Participants);
    }

    [Fact]
    public void RemoveParticipant_ShouldReturnFalseWhenNoMatch()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var organizer = new Participant(
            ParticipantId.FromString("p-1"),
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );
        var @event = Event.Create(
            id,
            publicId,
            "Team Meeting",
            organizer,
            PasscodeHash.FromBytes([1, 2, 3], [4, 5, 6])
        );

        bool removed = @event.RemoveParticipant(GuestId.FromString("uuid-999"));

        Assert.False(removed);
        Assert.Single(@event.Participants);
    }

    [Fact]
    public void Create_ShouldDefaultParamsToNullTimezone()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var participant = new Participant(
            ParticipantId.FromString("p-1"),
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );

        var @event = Event.Create(id, publicId, "Team Meeting", participant, null);

        Assert.Null(@event.Params.Timezone);
        Assert.Equal(30, @event.Params.IntervalMinutes);
        Assert.Equal(9, @event.Params.DayStartHour);
        Assert.Equal(21, @event.Params.DayEndHour);
    }

    [Fact]
    public void SetParams_ShouldReplaceParams()
    {
        var id = EventId.FromString("event-1");
        var publicId = PublicId.FromString("abc123");
        var participant = new Participant(
            ParticipantId.FromString("p-1"),
            GuestId.FromString("uuid-1"),
            "Alice",
            EventId.FromString("temp")
        );

        var @event = Event.Create(id, publicId, "Team Meeting", participant, null);

        @event.SetParams(new EventParams("Europe/Berlin", 15, 9, 17));

        Assert.Equal("Europe/Berlin", @event.Params.Timezone);
        Assert.Equal(15, @event.Params.IntervalMinutes);
        Assert.Equal(9, @event.Params.DayStartHour);
        Assert.Equal(17, @event.Params.DayEndHour);

        @event.SetParams(new EventParams(null, 60, 0, 24));

        Assert.Null(@event.Params.Timezone);
        Assert.Equal(60, @event.Params.IntervalMinutes);
        Assert.Equal(0, @event.Params.DayStartHour);
        Assert.Equal(24, @event.Params.DayEndHour);
    }

    [Fact]
    public void EventParams_ShouldThrowForInvalidInterval()
    {
        Assert.Throws<InvalidIntervalException>(() => new EventParams(null, 45, 9, 21));
    }

    [Fact]
    public void EventParams_ShouldThrowForInvalidDayWindow()
    {
        Assert.Throws<InvalidDayWindowException>(() => new EventParams(null, 30, 17, 9));
    }

    [Fact]
    public void EventParams_ShouldValidateIntervalBeforeDayWindow()
    {
        Assert.Throws<InvalidIntervalException>(() => new EventParams(null, 45, 17, 9));
    }

    private static readonly PasscodeHasher Hasher = new();

    private static Event NewEvent(PasscodeHash? passcodeHash) =>
        Event.Create(
            EventId.FromString("event-1"),
            PublicId.FromString("abc123"),
            "Team Meeting",
            new Participant(ParticipantId.FromString("p-1"), GuestId.FromString("uuid-1"), "Alice", EventId.FromString("temp")),
            passcodeHash
        );

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ANYTHING")]
    public void AcceptsPasscode_ShouldAcceptAnyPasscodeWhenNotProtected(string? passcode)
    {
        Assert.True(NewEvent(null).AcceptsPasscode(passcode, Hasher));
    }

    [Fact]
    public void AcceptsPasscode_ShouldAcceptTheMatchingPasscode()
    {
        Assert.True(NewEvent(Hasher.Hash("ABC234")).AcceptsPasscode("ABC234", Hasher));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("WRONG1")]
    [InlineData("abc234")]
    public void AcceptsPasscode_ShouldRejectMissingOrWrongPasscodeWhenProtected(string? passcode)
    {
        Assert.False(NewEvent(Hasher.Hash("ABC234")).AcceptsPasscode(passcode, Hasher));
    }
}
