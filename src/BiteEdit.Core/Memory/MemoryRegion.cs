using BiteEdit.Core.Processes;

namespace BiteEdit.Core.Memory;

public sealed record MemoryRegion(
    ulong BaseAddress,
    ulong Size,
    MemoryState State,
    MemoryProtection Protection,
    MemoryType Type)
{
    public ulong EndAddress => BaseAddress + Size;

    public string BaseAddressDisplay => $"0x{BaseAddress:X16}";

    public string SizeDisplay => Size >= 1024 * 1024
        ? $"{Size / (1024d * 1024d):N1} MB"
        : $"{Size / 1024d:N1} KB";

    public string ProtectionDisplay => Protection.ToString();

    public string TypeDisplay => Type.ToString();
}
