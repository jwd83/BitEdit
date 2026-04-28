using BiteEdit.Core.Memory;
using BiteEdit.Core.Processes;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Scans;

public sealed class ExactScanService
{
    private readonly MemoryMapService _memoryMapService;
    private readonly MemoryReader _memoryReader;

    public ExactScanService(
        MemoryMapService memoryMapService,
        MemoryReader memoryReader)
    {
        _memoryMapService = memoryMapService;
        _memoryReader = memoryReader;
    }

    public IReadOnlyList<ScanResult> Scan(
        ProcessAttachment attachment,
        ScanValueType valueType,
        string valueText,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var needle = valueType.ParseBytes(valueText);
        var regions = _memoryMapService.EnumerateReadableRegions(
            attachment.Handle,
            attachment.Target.Architecture);
        var results = new List<ScanResult>();
        var regionsScanned = 0;
        var bytesScanned = 0UL;

        progress?.Report(new ScanProgress(0, regions.Count, 0, 0));

        foreach (var region in regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ScanRegion(
                attachment.Handle,
                region,
                valueType,
                needle,
                results,
                ref bytesScanned,
                progress,
                regionsScanned,
                regions.Count,
                cancellationToken);

            regionsScanned++;
            progress?.Report(new ScanProgress(regionsScanned, regions.Count, bytesScanned, results.Count));
        }

        return results;
    }

    private void ScanRegion(
        SafeProcessHandle process,
        MemoryRegion region,
        ScanValueType valueType,
        byte[] needle,
        List<ScanResult> results,
        ref ulong bytesScanned,
        IProgress<ScanProgress>? progress,
        int regionsScanned,
        int totalRegions,
        CancellationToken cancellationToken)
    {
        var overlap = Array.Empty<byte>();
        var overlapAddress = region.BaseAddress;

        foreach (var block in _memoryReader.ReadRegion(
                     process,
                     region,
                     MemoryReader.DefaultChunkSize,
                     cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var canUseOverlap =
                overlap.Length > 0 &&
                overlapAddress + (ulong)overlap.Length == block.Address;
            var effectiveOverlap = canUseOverlap
                ? overlap
                : Array.Empty<byte>();
            var searchBytes = CombineOverlap(effectiveOverlap, block.Bytes);
            var searchBaseAddress = effectiveOverlap.Length == 0
                ? block.Address
                : overlapAddress;

            AddMatches(
                region,
                valueType,
                needle,
                searchBytes,
                searchBaseAddress,
                results);

            bytesScanned += (ulong)block.Bytes.Length;
            progress?.Report(new ScanProgress(regionsScanned, totalRegions, bytesScanned, results.Count));
            CaptureOverlap(block, needle.Length - 1, out overlap, out overlapAddress);
        }
    }

    private static byte[] CombineOverlap(byte[] overlap, byte[] bytes)
    {
        if (overlap.Length == 0)
        {
            return bytes;
        }

        var combined = new byte[overlap.Length + bytes.Length];
        Buffer.BlockCopy(overlap, 0, combined, 0, overlap.Length);
        Buffer.BlockCopy(bytes, 0, combined, overlap.Length, bytes.Length);
        return combined;
    }

    private static void CaptureOverlap(
        MemoryReadBlock block,
        int overlapLength,
        out byte[] overlap,
        out ulong overlapAddress)
    {
        if (overlapLength <= 0 || block.Bytes.Length <= 0)
        {
            overlap = Array.Empty<byte>();
            overlapAddress = block.Address + (ulong)block.Bytes.Length;
            return;
        }

        var length = Math.Min(overlapLength, block.Bytes.Length);
        overlap = block.Bytes[^length..];
        overlapAddress = block.Address + (ulong)(block.Bytes.Length - length);
    }

    private static void AddMatches(
        MemoryRegion region,
        ScanValueType valueType,
        byte[] needle,
        byte[] searchBytes,
        ulong searchBaseAddress,
        List<ScanResult> results)
    {
        var searchSpan = searchBytes.AsSpan();
        var needleSpan = needle.AsSpan();
        var index = 0;

        while (index <= searchSpan.Length - needleSpan.Length)
        {
            var matchIndex = searchSpan[index..].IndexOf(needleSpan);
            if (matchIndex < 0)
            {
                break;
            }

            var absoluteIndex = index + matchIndex;
            var address = searchBaseAddress + (ulong)absoluteIndex;
            if (address >= region.BaseAddress &&
                address + (ulong)needle.Length <= region.EndAddress)
            {
                results.Add(new ScanResult(address, valueType, needle.ToArray(), region));
            }

            index = absoluteIndex + 1;
        }
    }
}
