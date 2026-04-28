using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Processes;

public sealed class ProcessAttachment : IDisposable
{
    public ProcessAttachment(
        ProcessMetadata target,
        SafeProcessHandle handle,
        ProcessAccessRights accessRights)
    {
        Target = target;
        Handle = handle;
        AccessRights = accessRights;
    }

    public ProcessMetadata Target { get; }

    public SafeProcessHandle Handle { get; }

    public ProcessAccessRights AccessRights { get; }

    public bool CanWrite =>
        AccessRights.HasFlag(ProcessAccessRights.VirtualMemoryWrite) &&
        AccessRights.HasFlag(ProcessAccessRights.VirtualMemoryOperation);

    public void Dispose()
    {
        Handle.Dispose();
    }
}
