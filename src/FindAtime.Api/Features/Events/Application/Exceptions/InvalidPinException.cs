public sealed class InvalidPinException : Exception
{
    public InvalidPinException(string participantId)
        : base($"Invalid PIN for participant '{participantId}'.")
    {
    }
}
