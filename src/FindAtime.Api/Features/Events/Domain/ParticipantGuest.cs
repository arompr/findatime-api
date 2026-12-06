public class ParticipantGuest
{
    public ParticipantId ParticipantId { get; private set; }

    public GuestId GuestId { get; private set; }

    public EventId EventId { get; private set; }

    public DateTimeOffset LinkedAt { get; private set; }

    private ParticipantGuest() { }

    public ParticipantGuest(ParticipantId participantId, GuestId guestId, EventId eventId, DateTimeOffset linkedAt)
    {
        this.ParticipantId = participantId;
        this.GuestId = guestId;
        this.EventId = eventId;
        this.LinkedAt = linkedAt;
    }
}
