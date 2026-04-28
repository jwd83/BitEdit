using BiteEdit.Core.Memory;
using BiteEdit.Core.Scans;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Watches;

public sealed class WatchList
{
    private const int FreezeFailureLimit = 3;

    private readonly MemoryReader _memoryReader;
    private readonly MemoryWriter _memoryWriter;

    public WatchList(MemoryReader memoryReader, MemoryWriter memoryWriter)
    {
        _memoryReader = memoryReader;
        _memoryWriter = memoryWriter;
    }

    public WatchEntry CreateEntry(ScanResult result)
    {
        return new WatchEntry(
            result.AddressDisplay,
            result.Address,
            result.ValueType,
            result.CurrentValueBytes.ToArray());
    }

    public void Refresh(SafeProcessHandle process, IEnumerable<WatchEntry> entries)
    {
        foreach (var entry in entries)
        {
            RefreshEntry(process, entry);
        }
    }

    public void RefreshEntry(SafeProcessHandle process, WatchEntry entry)
    {
        if (entry.IsFrozen)
        {
            WriteFrozenValue(process, entry);
            return;
        }

        var bytes = _memoryReader.TryReadExact(
            process,
            entry.Address,
            entry.ValueType.ByteWidth());

        if (bytes is null)
        {
            entry.MarkUnreadable();
            return;
        }

        entry.UpdateCurrentValue(bytes);
    }

    public MemoryWriteResult WriteValue(
        SafeProcessHandle process,
        WatchEntry entry,
        string valueText)
    {
        var bytes = entry.ValueType.ParseBytes(valueText);
        var result = _memoryWriter.WriteAndVerify(process, entry.Address, bytes);
        if (result.Succeeded)
        {
            var verifiedBytes = result.VerifiedBytes ?? bytes;
            if (entry.IsFrozen)
            {
                entry.SetFrozenValue(verifiedBytes);
            }

            entry.MarkWritten(verifiedBytes);
            return result;
        }

        if (result.VerifiedBytes is not null)
        {
            entry.UpdateCurrentValue(result.VerifiedBytes);
        }

        entry.MarkWriteFailed(result.Message);
        return result;
    }

    public MemoryWriteResult EnableFreeze(SafeProcessHandle process, WatchEntry entry)
    {
        var frozenBytes = entry.CurrentValueBytes;
        if (frozenBytes is null)
        {
            RefreshEntry(process, entry);
            frozenBytes = entry.CurrentValueBytes;
        }

        if (frozenBytes is null)
        {
            entry.MarkWriteFailed("Cannot freeze unreadable value.");
            return MemoryWriteResult.Failed("Cannot freeze unreadable value.");
        }

        entry.SetFrozenValue(frozenBytes);
        return WriteFrozenValue(process, entry);
    }

    public void DisableFreeze(WatchEntry entry)
    {
        entry.ClearFrozenValue(entry.IsReadable ? "OK" : "Unreadable");
    }

    private MemoryWriteResult WriteFrozenValue(SafeProcessHandle process, WatchEntry entry)
    {
        if (entry.FrozenValueBytes is null)
        {
            entry.ClearFrozenValue("Freeze disabled");
            return MemoryWriteResult.Failed("No frozen value is stored.");
        }

        var result = _memoryWriter.WriteAndVerify(process, entry.Address, entry.FrozenValueBytes);
        if (result.Succeeded)
        {
            entry.UpdateCurrentValue(result.VerifiedBytes ?? entry.FrozenValueBytes);
            return result;
        }

        if (result.VerifiedBytes is not null)
        {
            entry.UpdateCurrentValue(result.VerifiedBytes);
        }

        entry.RecordFreezeFailure(result.Message, FreezeFailureLimit);
        return result;
    }
}
