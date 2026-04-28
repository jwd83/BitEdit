using System.Runtime.InteropServices;

namespace BiteEdit.Core.Processes;

[StructLayout(LayoutKind.Sequential)]
internal struct MemoryBasicInformation
{
    public nint BaseAddress;
    public nint AllocationBase;
    public MemoryProtection AllocationProtect;
    public ushort PartitionId;
    public nuint RegionSize;
    public MemoryState State;
    public MemoryProtection Protect;
    public MemoryType Type;
}
