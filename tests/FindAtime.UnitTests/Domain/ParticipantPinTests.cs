namespace FindAtime.UnitTests.Domain;

public class ParticipantPinTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly GuestId Original = GuestId.FromString("11111111-1111-1111-1111-111111111111");
    private static readonly GuestId Linked = GuestId.FromString("22222222-2222-2222-2222-222222222222");
    private static readonly GuestId Other = GuestId.FromString("33333333-3333-3333-3333-333333333333");

    private static Participant NewParticipant() =>
        new(ParticipantId.FromString(Guid.NewGuid().ToString()), Original, "Anna", EventId.FromString(Guid.NewGuid().ToString()));

    [Theory]
    [InlineData("1234", true)]
    [InlineData("12345678", true)]
    [InlineData("0000", true)]
    [InlineData("123", false)]
    [InlineData("123456789", false)]
    [InlineData("12a4", false)]
    [InlineData("abcd", false)]
    [InlineData("12 34", false)]
    [InlineData(" 1234", false)]
    [InlineData("١٢٣٤", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidFormat_ShouldAcceptOnlyFourToEightAsciiDigits(string? pin, bool expected)
    {
        Assert.Equal(expected, ParticipantPinPolicy.IsValidFormat(pin));
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(6, 960)]
    [InlineData(7, 1440)]
    [InlineData(50, 1440)]
    public void LockoutFor_ShouldDoubleFromFifteenMinutesUpToADay(int lockoutCount, int expectedMinutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), ParticipantPinPolicy.LockoutFor(lockoutCount));
    }

    [Fact]
    public void NewParticipant_ShouldHaveNoPin()
    {
        var participant = NewParticipant();

        Assert.False(participant.HasPin);
        Assert.Null(participant.PinHash);
    }

    [Fact]
    public void SetPin_ShouldStoreTheHash()
    {
        var participant = NewParticipant();
        var hash = PasscodeHash.FromBytes([1, 2], [3, 4]);

        participant.SetPin(hash);

        Assert.True(participant.HasPin);
        Assert.Equal(hash, participant.PinHash);
    }

    [Fact]
    public void RecordFailedPinAttempt_ShouldNotLockBeforeTheFifthFailure()
    {
        var participant = NewParticipant();

        for (var i = 0; i < ParticipantPinPolicy.MaxFailedAttempts - 1; i++)
            participant.RecordFailedPinAttempt(Now);

        Assert.False(participant.IsPinLocked(Now));
        Assert.Equal(4, participant.PinFailedAttempts);
    }

    [Fact]
    public void RecordFailedPinAttempt_ShouldLockForFifteenMinutesAtTheFifthFailure()
    {
        var participant = NewParticipant();

        for (var i = 0; i < ParticipantPinPolicy.MaxFailedAttempts; i++)
            participant.RecordFailedPinAttempt(Now);

        Assert.True(participant.IsPinLocked(Now));
        Assert.True(participant.IsPinLocked(Now.AddMinutes(15).AddTicks(-1)));
        Assert.False(participant.IsPinLocked(Now.AddMinutes(15)));
        Assert.Equal(0, participant.PinFailedAttempts);
        Assert.Equal(1, participant.PinLockoutCount);
    }

    [Fact]
    public void RecordFailedPinAttempt_ShouldDoubleEachFurtherLockoutUpToADay()
    {
        var participant = NewParticipant();
        var clock = Now;
        var expected = new[] { 15, 30, 60, 120, 240, 480, 960, 1440, 1440 };

        foreach (var minutes in expected)
        {
            for (var i = 0; i < ParticipantPinPolicy.MaxFailedAttempts; i++)
                participant.RecordFailedPinAttempt(clock);

            Assert.Equal(clock.AddMinutes(minutes), participant.PinLockedUntil);
            clock = participant.PinLockedUntil!.Value;
        }
    }

    [Fact]
    public void LinkGuest_ShouldResetAttemptsLockoutAndCount()
    {
        var participant = NewParticipant();
        for (var i = 0; i < ParticipantPinPolicy.MaxFailedAttempts + 2; i++)
            participant.RecordFailedPinAttempt(Now);

        participant.LinkGuest(Linked, Now);

        Assert.Equal(0, participant.PinFailedAttempts);
        Assert.Equal(0, participant.PinLockoutCount);
        Assert.Null(participant.PinLockedUntil);
        Assert.False(participant.IsPinLocked(Now));
    }

    [Fact]
    public void IsOwnedBy_ShouldMatchOriginalAndLinkedGuestsOnly()
    {
        var participant = NewParticipant();
        participant.LinkGuest(Linked, Now);

        Assert.True(participant.IsOwnedBy(Original));
        Assert.True(participant.IsOwnedBy(Linked));
        Assert.False(participant.IsOwnedBy(Other));
    }

    [Fact]
    public void LinkGuest_ShouldRecordTheLink()
    {
        var participant = NewParticipant();

        participant.LinkGuest(Linked, Now);

        var link = Assert.Single(participant.LinkedGuests);
        Assert.Equal(Linked, link.GuestId);
        Assert.Equal(participant.ParticipantId, link.ParticipantId);
        Assert.Equal(participant.EventId, link.EventId);
        Assert.Equal(Now, link.LinkedAt);
    }

    [Fact]
    public void LinkGuest_ShouldBeIdempotent()
    {
        var participant = NewParticipant();

        participant.LinkGuest(Linked, Now);
        participant.LinkGuest(Linked, Now.AddMinutes(1));
        participant.LinkGuest(Original, Now);

        Assert.Single(participant.LinkedGuests);
    }

    [Fact]
    public void Event_FindParticipantByGuest_ShouldResolveLinkedGuests()
    {
        var organizer = NewParticipant();
        var @event = Event.Create(EventId.FromString(Guid.NewGuid().ToString()), PublicId.FromString("abc123"), "E", organizer, null);
        organizer.LinkGuest(Linked, Now);

        Assert.Same(organizer, @event.FindParticipantByGuest(Original));
        Assert.Same(organizer, @event.FindParticipantByGuest(Linked));
        Assert.Null(@event.FindParticipantByGuest(Other));
    }

    [Fact]
    public void Event_RemoveParticipant_ShouldRemoveTheParticipantForALinkedGuest()
    {
        var organizer = NewParticipant();
        var @event = Event.Create(EventId.FromString(Guid.NewGuid().ToString()), PublicId.FromString("abc123"), "E", organizer, null);
        var friend = new Participant(ParticipantId.FromString(Guid.NewGuid().ToString()), Other, "Ben", @event.Id);
        @event.AddParticipant(friend);
        friend.LinkGuest(Linked, Now);

        Assert.True(@event.RemoveParticipant(Linked));

        Assert.Single(@event.Participants);
        Assert.Null(@event.FindParticipantByGuest(Other));
    }
}
