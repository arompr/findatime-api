public sealed class PinLockedException : Exception
{
    public PinLockedException(string participantId, DateTimeOffset lockedUntil)
        : base($"Too many wrong PINs for participant '{participantId}'. Try again after {lockedUntil:O}.")
    {
    }
}
