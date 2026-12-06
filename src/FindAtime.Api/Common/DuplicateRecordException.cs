public sealed class DuplicateRecordException : Exception
{
    public DuplicateRecordException(Exception innerException)
        : base("The change conflicts with a record that already exists.", innerException)
    {
    }
}
