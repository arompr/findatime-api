public class ListEventParticipants
{
    private EventRepository _eventRepository;
    private ReadEventService _readEventService;
    private PasscodeHasher _passcodeHasher;

    public ListEventParticipants(EventRepository eventRepository, ReadEventService readEventService, PasscodeHasher passcodeHasher)
    {
        this._eventRepository = eventRepository;
        this._readEventService = readEventService;
        this._passcodeHasher = passcodeHasher;
    }

    public async Task<IReadOnlyList<EventParticipantDto>> Execute(string publicId, string? passcode)
    {
        Event? domainEvent = await this._eventRepository.GetByPublicId(publicId);
        if (domainEvent is null)
            throw new EventNotFoundException(publicId);

        if (domainEvent.IsPasscodeProtected
            && (string.IsNullOrEmpty(passcode) || !this._passcodeHasher.Verify(passcode, domainEvent.PasscodeHash!)))
            throw new InvalidPasscodeException(publicId);

        return await this._readEventService.GetParticipants(publicId);
    }
}
