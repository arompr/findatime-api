using System.ComponentModel.DataAnnotations.Schema;

[Table("participants")]
public class Participant
{
    private readonly List<ParticipantGuest> _linkedGuests = [];

    [Column("id")]
    public ParticipantId ParticipantId { get; set; }

    [Column("guest_id")]
    public GuestId GuestId { get; set; }

    [Column("name")]
    public string Name { get; set; }

    [Column("event_id")]
    public EventId EventId { get; set; }

    // Recorded on join for future use; nothing reads it yet. The event's own
    // timezone (EventParams.Timezone) is what anchors hours and slots.
    [Column("timezone")]
    public string? Timezone { get; set; }

    public PasscodeHash? PinHash { get; private set; }

    public bool HasPin => this.PinHash is not null;

    [Column("pin_failed_attempts")]
    public int PinFailedAttempts { get; private set; }

    [Column("pin_locked_until")]
    public DateTimeOffset? PinLockedUntil { get; private set; }

    [Column("pin_lockout_count")]
    public int PinLockoutCount { get; private set; }

    public IReadOnlyCollection<ParticipantGuest> LinkedGuests => _linkedGuests;

    public Participant(ParticipantId participantId, GuestId guestId, string name, EventId eventId)
    {
        this.ParticipantId = participantId;
        this.GuestId = guestId;
        this.Name = name;
        this.EventId = eventId;
    }

    public void SetTimezone(string? timezone)
    {
        this.Timezone = timezone;
    }

    public void SetPin(PasscodeHash pin)
    {
        this.PinHash = pin;
    }

    public bool IsPinLocked(DateTimeOffset now) =>
        this.PinLockedUntil is { } lockedUntil && now < lockedUntil;

    public void RecordFailedPinAttempt(DateTimeOffset now)
    {
        this.PinFailedAttempts++;
        if (this.PinFailedAttempts < ParticipantPinPolicy.MaxFailedAttempts)
            return;

        this.PinLockedUntil = now + ParticipantPinPolicy.LockoutFor(this.PinLockoutCount);
        this.PinLockoutCount++;
        this.PinFailedAttempts = 0;
    }

    public bool IsOwnedBy(GuestId guestId) =>
        this.GuestId == guestId || this._linkedGuests.Any(g => g.GuestId == guestId);

    public void LinkGuest(GuestId guestId, DateTimeOffset now)
    {
        this.PinFailedAttempts = 0;
        this.PinLockoutCount = 0;
        this.PinLockedUntil = null;

        if (this.IsOwnedBy(guestId))
            return;

        this._linkedGuests.Add(new ParticipantGuest(this.ParticipantId, guestId, this.EventId, now));
    }
}
