using System.Runtime.InteropServices;
using BiteEdit.Core.Processes;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Memory;

public sealed class MemoryMapService
{
    private static readonly nuint MemoryBasicInformationSize =
        (nuint)Marshal.SizeOf<MemoryBasicInformation>();

    public IReadOnlyList<MemoryRegion> EnumerateReadableRegions(
        SafeProcessHandle process,
        ProcessArchitecture targetArchitecture)
    {
        var regions = new List<MemoryRegion>();
        var maximumAddress = GetMaximumApplicationAddress(targetArchitecture);
        var address = 0UL;

        while (address < maximumAddress)
        {
            var queryAddress = unchecked((nint)address);
            var result = NativeMethods.VirtualQueryEx(
                process,
                queryAddress,
                out var information,
                MemoryBasicInformationSize);

            if (result == 0)
            {
                break;
            }

            var baseAddress = unchecked((ulong)information.BaseAddress);
            var regionSize = unchecked((ulong)information.RegionSize);
            if (regionSize == 0)
            {
                break;
            }

            if (IsReadableCommittedRegion(information))
            {
                regions.Add(new MemoryRegion(
                    baseAddress,
                    regionSize,
                    information.State,
                    information.Protect,
                    information.Type));
            }

            var nextAddress = baseAddress + regionSize;
            if (nextAddress <= address)
            {
                break;
            }

            address = nextAddress;
        }

        return regions;
    }

    private static bool IsReadableCommittedRegion(MemoryBasicInformation information)
    {
        if (information.State != MemoryState.Commit)
        {
            return false;
        }

        if (information.Protect.HasFlag(MemoryProtection.NoAccess) ||
            information.Protect.HasFlag(MemoryProtection.Guard))
        {
            return false;
        }

        var baseProtection = information.Protect &
            ~(MemoryProtection.Guard |
              MemoryProtection.NoCache |
              MemoryProtection.WriteCombine);

        return baseProtection is MemoryProtection.ReadOnly or
            MemoryProtection.ReadWrite or
            MemoryProtection.WriteCopy or
            MemoryProtection.ExecuteRead or
            MemoryProtection.ExecuteReadWrite or
            MemoryProtection.ExecuteWriteCopy;
    }

    private static ulong GetMaximumApplicationAddress(ProcessArchitecture targetArchitecture)
    {
        NativeMethods.GetNativeSystemInfo(out var systemInfo);
        var nativeMaximum = unchecked((ulong)systemInfo.MaximumApplicationAddress);

        return targetArchitecture == ProcessArchitecture.X86
            ? Math.Min(nativeMaximum, uint.MaxValue)
            : nativeMaximum;
    }
}
