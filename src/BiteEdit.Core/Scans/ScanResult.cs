using BiteEdit.Core.Memory;

namespace BiteEdit.Core.Scans;

public sealed record ScanResult(
    ulong Address,
    ScanValueType ValueType,
    byte[] CurrentValueBytes,
    MemoryRegion Region,
    byte[]? PreviousValueBytes = null)
{
    public string AddressDisplay => $"0x{Address:X16}";

    public string CurrentValueDisplay => ValueType.FormatBytes(CurrentValueBytes);

    public string PreviousValueDisplay => PreviousValueBytes is null
        ? "-"
        : ValueType.FormatBytes(PreviousValueBytes);

    public string RegionProtectionDisplay => Region.ProtectionDisplay;

    public string RegionTypeDisplay => Region.TypeDisplay;
}
