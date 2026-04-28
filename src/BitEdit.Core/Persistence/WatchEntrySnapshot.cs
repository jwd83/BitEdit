using BitEdit.Core.Scans;
using BitEdit.Core.Watches;

namespace BitEdit.Core.Persistence;

public sealed record WatchEntrySnapshot(
    string Label,
    ulong Address,
    ScanValueType ValueType,
    string? FrozenValueHex)
{
    public static WatchEntrySnapshot FromWatchEntry(WatchEntry entry)
    {
        return new WatchEntrySnapshot(
            entry.Label,
            entry.Address,
            entry.ValueType,
            entry.FrozenValueBytes is null ? null : Convert.ToHexString(entry.FrozenValueBytes));
    }

    public WatchEntry ToWatchEntry()
    {
        var entry = new WatchEntry(Label, Address, ValueType);
        if (!string.IsNullOrWhiteSpace(FrozenValueHex))
        {
            entry.SetFrozenValue(Convert.FromHexString(FrozenValueHex));
        }

        return entry;
    }
}
