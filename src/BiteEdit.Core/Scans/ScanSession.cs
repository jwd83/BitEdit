using BiteEdit.Core.Memory;
using BiteEdit.Core.Processes;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Scans;

public sealed class ScanSession
{
    public const long DefaultUnknownInitialMemoryCapBytes = 32L * 1024L * 1024L;

    private const int EstimatedUnknownResultOverheadBytes = 96;

    private readonly MemoryMapService _memoryMapService;
    private readonly MemoryReader _memoryReader;
    private readonly long _unknownInitialMemoryCapBytes;

    public ScanSession(
        MemoryMapService memoryMapService,
        MemoryReader memoryReader,
        long unknownInitialMemoryCapBytes = DefaultUnknownInitialMemoryCapBytes)
    {
        if (unknownInitialMemoryCapBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(unknownInitialMemoryCapBytes),
                "Unknown initial scan memory cap must be positive.");
        }

        _memoryMapService = memoryMapService;
        _memoryReader = memoryReader;
        _unknownInitialMemoryCapBytes = unknownInitialMemoryCapBytes;
    }

    public ScanValueType? ValueType { get; private set; }

    public IReadOnlyList<ScanResult> Results { get; private set; } =
        Array.Empty<ScanResult>();

    public bool HasResults => Results.Count > 0;

    public void Clear()
    {
        ValueType = null;
        Results = Array.Empty<ScanResult>();
    }

    public ScanRunResult FirstScan(
        ProcessAttachment attachment,
        ScanMode mode,
        ScanValueType valueType,
        string valueText,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!mode.CanRunAsFirstScan())
        {
            throw new InvalidOperationException(
                $"{mode.DisplayName()} requires an existing result set.");
        }

        var result = mode switch
        {
            ScanMode.Exact => RunExactFirstScan(
                attachment,
                valueType,
                valueText,
                progress,
                cancellationToken),
            ScanMode.Unknown => RunUnknownInitialScan(
                attachment,
                valueType,
                progress,
                cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
        };

        ValueType = valueType;
        Results = result.Results;
        return result;
    }

    public ScanRunResult NextScan(
        ProcessAttachment attachment,
        ScanMode mode,
        string valueText,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!mode.CanRunAsNextScan())
        {
            throw new InvalidOperationException(
                $"{mode.DisplayName()} can only be used as a first scan.");
        }

        if (Results.Count == 0 || ValueType is null)
        {
            throw new InvalidOperationException("Run a first scan before narrowing results.");
        }

        var valueType = ValueType.Value;
        var targetBytes = mode.RequiresValue()
            ? valueType.ParseBytes(valueText)
            : null;
        var narrowedResults = new List<ScanResult>();
        var byteWidth = valueType.ByteWidth();
        var candidatesChecked = 0;
        var bytesScanned = 0UL;

        progress?.Report(new ScanProgress(0, Results.Count, 0, 0));

        foreach (var result in Results)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var currentBytes = _memoryReader.TryReadExact(
                attachment.Handle,
                result.Address,
                byteWidth);

            candidatesChecked++;

            if (currentBytes is not null)
            {
                bytesScanned += (ulong)currentBytes.Length;
                if (MatchesFollowUpMode(valueType, mode, result.CurrentValueBytes, currentBytes, targetBytes))
                {
                    narrowedResults.Add(result with
                    {
                        PreviousValueBytes = result.CurrentValueBytes,
                        CurrentValueBytes = currentBytes
                    });
                }
            }

            if (candidatesChecked % 2048 == 0)
            {
                progress?.Report(new ScanProgress(
                    candidatesChecked,
                    Results.Count,
                    bytesScanned,
                    narrowedResults.Count));
            }
        }

        progress?.Report(new ScanProgress(
            candidatesChecked,
            Results.Count,
            bytesScanned,
            narrowedResults.Count));

        Results = narrowedResults;
        return new ScanRunResult(narrowedResults, false);
    }

    private ScanRunResult RunExactFirstScan(
        ProcessAttachment attachment,
        ScanValueType valueType,
        string valueText,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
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
            ScanRegionForExactMatches(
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

        return new ScanRunResult(results, false);
    }

    private ScanRunResult RunUnknownInitialScan(
        ProcessAttachment attachment,
        ScanValueType valueType,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var regions = _memoryMapService.EnumerateReadableRegions(
            attachment.Handle,
            attachment.Target.Architecture);
        var results = new List<ScanResult>();
        var maxResults = CalculateUnknownInitialResultCap(valueType);
        var regionsScanned = 0;
        var bytesScanned = 0UL;
        var resultLimitReached = false;

        progress?.Report(new ScanProgress(0, regions.Count, 0, 0));

        foreach (var region in regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resultLimitReached = ScanRegionForUnknownInitialValues(
                attachment.Handle,
                region,
                valueType,
                maxResults,
                results,
                ref bytesScanned,
                progress,
                regionsScanned,
                regions.Count,
                cancellationToken);

            regionsScanned++;
            progress?.Report(new ScanProgress(regionsScanned, regions.Count, bytesScanned, results.Count));

            if (resultLimitReached)
            {
                break;
            }
        }

        return new ScanRunResult(results, resultLimitReached);
    }

    private void ScanRegionForExactMatches(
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

            AddExactMatches(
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

    private bool ScanRegionForUnknownInitialValues(
        SafeProcessHandle process,
        MemoryRegion region,
        ScanValueType valueType,
        int maxResults,
        List<ScanResult> results,
        ref ulong bytesScanned,
        IProgress<ScanProgress>? progress,
        int regionsScanned,
        int totalRegions,
        CancellationToken cancellationToken)
    {
        var byteWidth = valueType.ByteWidth();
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

            bytesScanned += (ulong)block.Bytes.Length;
            if (AddUnknownInitialValues(
                    region,
                    valueType,
                    searchBytes,
                    searchBaseAddress,
                    maxResults,
                    results))
            {
                progress?.Report(new ScanProgress(regionsScanned, totalRegions, bytesScanned, results.Count));
                return true;
            }

            progress?.Report(new ScanProgress(regionsScanned, totalRegions, bytesScanned, results.Count));
            CaptureOverlap(block, byteWidth - 1, out overlap, out overlapAddress);
        }

        return false;
    }

    private int CalculateUnknownInitialResultCap(ScanValueType valueType)
    {
        var estimatedBytesPerResult =
            valueType.ByteWidth() +
            sizeof(ulong) +
            EstimatedUnknownResultOverheadBytes;
        var maxResults = _unknownInitialMemoryCapBytes / estimatedBytesPerResult;

        return (int)Math.Max(1, Math.Min(int.MaxValue, maxResults));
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

    private static void AddExactMatches(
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

    private static bool AddUnknownInitialValues(
        MemoryRegion region,
        ScanValueType valueType,
        byte[] searchBytes,
        ulong searchBaseAddress,
        int maxResults,
        List<ScanResult> results)
    {
        var byteWidth = valueType.ByteWidth();
        var searchSpan = searchBytes.AsSpan();

        for (var index = 0; index <= searchSpan.Length - byteWidth; index++)
        {
            var address = searchBaseAddress + (ulong)index;
            if (address < region.BaseAddress ||
                address + (ulong)byteWidth > region.EndAddress ||
                (address - region.BaseAddress) % (ulong)byteWidth != 0)
            {
                continue;
            }

            results.Add(new ScanResult(
                address,
                valueType,
                searchSpan.Slice(index, byteWidth).ToArray(),
                region));

            if (results.Count >= maxResults)
            {
                return true;
            }

            index += byteWidth - 1;
        }

        return false;
    }

    private static bool MatchesFollowUpMode(
        ScanValueType valueType,
        ScanMode mode,
        byte[] previousBytes,
        byte[] currentBytes,
        byte[]? targetBytes)
    {
        return mode switch
        {
            ScanMode.Exact => targetBytes is not null && currentBytes.AsSpan().SequenceEqual(targetBytes),
            ScanMode.Changed => !currentBytes.AsSpan().SequenceEqual(previousBytes),
            ScanMode.Unchanged => currentBytes.AsSpan().SequenceEqual(previousBytes),
            ScanMode.Increased => valueType.CompareBytes(previousBytes, currentBytes) < 0,
            ScanMode.Decreased => valueType.CompareBytes(previousBytes, currentBytes) > 0,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
        };
    }
}
