namespace BiteEdit.Core.Memory;

public sealed record MemoryWriteResult(
    bool Succeeded,
    string Message,
    byte[]? VerifiedBytes = null)
{
    public static MemoryWriteResult Failed(string message)
    {
        return new MemoryWriteResult(false, message);
    }
}
