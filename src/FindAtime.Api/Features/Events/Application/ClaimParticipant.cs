public class ClaimParticipant
{
    private EventRepository _eventRepository;
    private PasscodeHasher _passcodeHasher;
    private TimeProvider _timeProvider;

    public ClaimParticipant(EventRepository eventRepository, PasscodeHasher passcodeHasher, TimeProvider timeProvider)
    {
        this._eventRepository = eventRepository;
        this._passcodeHasher = passcodeHasher;
        this._timeProvider = timeProvider;
    }

    public async Task<ClaimParticipantResponse> Execute(string publicId, Guid participantId, Guid guestId, string pin, string? passcode)
    {
        Event? domainEvent = await this._eventRepository.GetByPublicId(publicId);
        if (domainEvent is null)
            throw new EventNotFoundException(publicId);

        if (domainEvent.IsPasscodeProtected
            && (string.IsNullOrEmpty(passcode) || !this._passcodeHasher.Verify(passcode, domainEvent.PasscodeHash!)))
            throw new InvalidPasscodeException(publicId);

        Participant? participant = domainEvent.FindParticipant(ParticipantId.FromString(participantId.ToString()));
        if (participant is null)
            throw new ParticipantNotFoundException(publicId, participantId.ToString());

        GuestId caller = GuestId.FromString(guestId.ToString());
        if (participant.IsOwnedBy(caller))
            return new ClaimParticipantResponse(participant.ParticipantId.Value, participant.Name);

        if (domainEvent.FindParticipantByGuest(caller) is not null)
            throw new ParticipantAlreadyJoinedException(publicId);

        if (!participant.HasPin)
            throw new PinNotSetException(participant.ParticipantId.Value);

        await using ParticipantLock? pinLock = await this._eventRepository.LockParticipant(participant);
        if (pinLock is null)
            throw new ParticipantNotFoundException(publicId, participantId.ToString());

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        if (participant.IsPinLocked(now))
            throw new PinLockedException(participant.ParticipantId.Value, participant.PinLockedUntil!.Value);

        if (!this._passcodeHasher.Verify(pin, participant.PinHash!))
        {
            participant.RecordFailedPinAttempt(now);
            await this._eventRepository.Save(domainEvent);
            await pinLock.Commit();
            throw new InvalidPinException(participant.ParticipantId.Value);
        }

        participant.LinkGuest(caller, now);
        try
        {
            await this._eventRepository.Save(domainEvent);
        }
        catch (DuplicateRecordException)
        {
            throw new ParticipantAlreadyJoinedException(publicId);
        }
        await pinLock.Commit();

        return new ClaimParticipantResponse(participant.ParticipantId.Value, participant.Name);
    }
}
