using System;

namespace BiteEdit.Core.Processes;

[Flags]
public enum ProcessAccessRights : uint
{
    QueryLimitedInformation = 0x1000,
    VirtualMemoryRead = 0x0010,
    VirtualMemoryWrite = 0x0020,
    VirtualMemoryOperation = 0x0008
}
