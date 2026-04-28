using BiteEdit.Core.Memory;
using BiteEdit.Core.Scans;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Watches;

public sealed class WatchList
{
    private readonly MemoryReader _memoryReader;

    public WatchList(MemoryReader memoryReader)
    {
        _memoryReader = memoryReader;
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
}
