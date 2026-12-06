public sealed class PinNotSetException : Exception
{
    public PinNotSetException(string participantId)
        : base($"Participant '{participantId}' has no PIN, so it cannot be claimed.")
    {
    }
}
