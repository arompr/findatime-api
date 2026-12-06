public class JoinEvent
{
    private EventRepository _eventRepository;
    private ParticipantFactory _participantFactory;
    private PasscodeHasher _passcodeHasher;
    private TimezoneConverter _timezoneConverter;

    public JoinEvent(EventRepository eventRepository, ParticipantFactory participantFactory, PasscodeHasher passcodeHasher, TimezoneConverter timezoneConverter)
    {
        this._eventRepository = eventRepository;
        this._participantFactory = participantFactory;
        this._passcodeHasher = passcodeHasher;
        this._timezoneConverter = timezoneConverter;
    }

    public async Task<JoinEventResponse> Execute(string publicId, string? passcode, string guestId, string participantName, string timezone, string? pin = null)
    {
        Event? domainEvent = await this._eventRepository.GetByPublicId(publicId);
        if (domainEvent is null)
            throw new EventNotFoundException(publicId);

        if (domainEvent.IsPasscodeProtected
            && (string.IsNullOrEmpty(passcode) || !this._passcodeHasher.Verify(passcode, domainEvent.PasscodeHash!)))
            throw new InvalidPasscodeException(publicId);

        var requestGuestId = GuestId.FromString(guestId);
        if (domainEvent.FindParticipantByGuest(requestGuestId) is not null)
            throw new ParticipantAlreadyJoinedException(publicId);

        this._timezoneConverter.Resolve(timezone);

        PasscodeHash? pinHash = pin is null ? null : this._passcodeHasher.Hash(pin);
        Participant participant = this._participantFactory.CreateParticipant(guestId, participantName, domainEvent.Id, timezone, pinHash);
        domainEvent.AddParticipant(participant);
        await this._eventRepository.Save(domainEvent);

        return new JoinEventResponse(participant.ParticipantId.Value, participant.Name);
    }
}
