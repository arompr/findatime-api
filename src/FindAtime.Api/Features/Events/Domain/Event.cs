using System.ComponentModel.DataAnnotations.Schema;

[Table("events")]
[Index(nameof(PublicId), IsUnique = true)]
public class Event
{
    private readonly List<Participant> _participants = [];

    [Column("id")]
    public EventId Id { get; private set; }

    [Column("public_id")]
    public PublicId PublicId { get; private set; }

    [Column("name")]
    public string Name { get; private set; } = null!;

    [Column("organizer_participant_id")]
    public ParticipantId OrganizerParticipantId { get; private set; }

    public EventParams Params { get; private set; }

    public PasscodeHash? PasscodeHash { get; private set; }

    public bool IsPasscodeProtected => this.PasscodeHash is not null;

    public bool AcceptsPasscode(string? passcode, PasscodeHasher passcodeHasher) =>
        this.PasscodeHash is null
        || (!string.IsNullOrEmpty(passcode) && passcodeHasher.Verify(passcode, this.PasscodeHash));

    public IReadOnlyCollection<Participant> Participants => _participants;

    private Event() { }

    public Event(
        EventId id,
        PublicId publicId,
        string name,
        ParticipantId organizerParticipantId,
        PasscodeHash? passcodeHash,
        EventParams eventParams,
        List<Participant> participants
    )
    {
        this.Id = id;
        this.PublicId = publicId;
        this.Name = name;
        this.OrganizerParticipantId = organizerParticipantId;
        this.PasscodeHash = passcodeHash;
        this.Params = eventParams;
        this._participants = [.. participants];
    }

    public void SetParams(EventParams @params)
    {
        this.Params = @params;
    }

    public static Event Create(
        EventId id,
        PublicId publicId,
        string name,
        Participant organizer,
        PasscodeHash? passcodeHash,
        string? timezone = null
    )
    {
        organizer.EventId = id;
        return new Event(id, publicId, name, organizer.ParticipantId, passcodeHash, new EventParams(timezone, Interval.DefaultMinutes, DayWindow.DefaultStartHour, DayWindow.DefaultEndHour), [organizer]);
    }

    public void AddParticipant(Participant participant)
    {
        participant.EventId = this.Id;
        this._participants.Add(participant);
    }

    public bool RemoveParticipant(GuestId guestId)
    {
        Participant? participant = this.FindParticipantByGuest(guestId);
        return participant is not null && this._participants.Remove(participant);
    }

    public Participant? FindParticipantByGuest(GuestId guestId) =>
        this._participants.SingleOrDefault(p => p.IsOwnedBy(guestId));

    public Participant? FindParticipant(ParticipantId participantId) =>
        this._participants.SingleOrDefault(p => p.ParticipantId == participantId);
}
