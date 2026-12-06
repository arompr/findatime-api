public class ParticipantFactory
{
    public Participant CreateParticipant(string guestId, string name, EventId eventId, string? timezone = null, PasscodeHash? pin = null)
    {
        Participant participant = new Participant(
            ParticipantId.FromString(Guid.NewGuid().ToString()),
            GuestId.FromString(guestId),
            name,
            eventId
        );
        participant.SetTimezone(timezone);
        if (pin is not null)
            participant.SetPin(pin);
        return participant;
    }
}
