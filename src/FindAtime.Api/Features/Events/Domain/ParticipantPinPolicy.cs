public static class ParticipantPinPolicy
{
    public const int MinLength = 4;
    public const int MaxLength = 8;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan BaseLockout = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxLockout = TimeSpan.FromHours(24);

    public static bool IsValidFormat(string? pin) =>
        pin is not null
        && pin.Length is >= MinLength and <= MaxLength
        && pin.All(char.IsAsciiDigit);

    public static TimeSpan LockoutFor(int lockoutCount)
    {
        int doublings = Math.Clamp(lockoutCount, 0, 16);
        TimeSpan lockout = BaseLockout * Math.Pow(2, doublings);
        return lockout < MaxLockout ? lockout : MaxLockout;
    }
}
