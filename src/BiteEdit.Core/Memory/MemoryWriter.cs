using System.ComponentModel;
using System.Runtime.InteropServices;
using BiteEdit.Core.Processes;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Memory;

public sealed class MemoryWriter
{
    private readonly MemoryReader _memoryReader;

    public MemoryWriter(MemoryReader memoryReader)
    {
        _memoryReader = memoryReader;
    }

    public MemoryWriteResult WriteAndVerify(
        SafeProcessHandle process,
        ulong address,
        byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            throw new ArgumentException("At least one byte is required.", nameof(bytes));
        }

        var success = NativeMethods.WriteProcessMemory(
            process,
            unchecked((nint)address),
            bytes,
            (nuint)bytes.Length,
            out var bytesWritten);

        if (!success || bytesWritten != (nuint)bytes.Length)
        {
            var error = Marshal.GetLastPInvokeError();
            var detail = error == 0
                ? "WriteProcessMemory did not write the full value."
                : new Win32Exception(error).Message;

            return MemoryWriteResult.Failed($"Write failed: {detail}");
        }

        var verifiedBytes = _memoryReader.TryReadExact(process, address, bytes.Length);
        if (verifiedBytes is null)
        {
            return MemoryWriteResult.Failed("Write completed, but read-back failed.");
        }

        if (!verifiedBytes.AsSpan().SequenceEqual(bytes))
        {
            return new MemoryWriteResult(
                false,
                "Write completed, but read-back differed.",
                verifiedBytes);
        }

        return new MemoryWriteResult(true, "Write verified.", verifiedBytes);
    }
}
