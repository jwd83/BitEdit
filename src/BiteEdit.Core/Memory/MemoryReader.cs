using BiteEdit.Core.Processes;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Memory;

public sealed class MemoryReader
{
    public const int DefaultChunkSize = 1024 * 1024;
    private const int MinimumSplitReadSize = 4096;

    public IEnumerable<MemoryReadBlock> ReadRegion(
        SafeProcessHandle process,
        MemoryRegion region,
        int chunkSize = DefaultChunkSize,
        CancellationToken cancellationToken = default)
    {
        if (chunkSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be positive.");
        }

        var offset = 0UL;
        while (offset < region.Size)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var bytesToRead = (int)Math.Min((ulong)chunkSize, region.Size - offset);
            foreach (var block in ReadBlock(
                process,
                region.BaseAddress + offset,
                bytesToRead,
                cancellationToken))
            {
                yield return block;
            }

            offset += (ulong)bytesToRead;
        }
    }

    public byte[]? TryReadExact(
        SafeProcessHandle process,
        ulong address,
        int byteCount)
    {
        if (byteCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(byteCount), "Byte count must be positive.");
        }

        var buffer = new byte[byteCount];
        var success = NativeMethods.ReadProcessMemory(
            process,
            unchecked((nint)address),
            buffer,
            (nuint)buffer.Length,
            out var bytesRead);

        return success && bytesRead == (nuint)byteCount
            ? buffer
            : null;
    }

    private static IEnumerable<MemoryReadBlock> ReadBlock(
        SafeProcessHandle process,
        ulong address,
        int byteCount,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var buffer = new byte[byteCount];
        var success = NativeMethods.ReadProcessMemory(
            process,
            unchecked((nint)address),
            buffer,
            (nuint)buffer.Length,
            out var bytesRead);

        if (success && bytesRead > 0)
        {
            var bytes = bytesRead == (nuint)buffer.Length
                ? buffer
                : buffer[..(int)bytesRead];

            yield return new MemoryReadBlock(address, bytes);
            yield break;
        }

        if (byteCount <= MinimumSplitReadSize)
        {
            yield break;
        }

        var leftSize = byteCount / 2;
        var rightSize = byteCount - leftSize;

        foreach (var block in ReadBlock(process, address, leftSize, cancellationToken))
        {
            yield return block;
        }

        foreach (var block in ReadBlock(process, address + (ulong)leftSize, rightSize, cancellationToken))
        {
            yield return block;
        }
    }
}
