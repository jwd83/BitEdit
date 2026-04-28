using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace BiteEdit.Core.Processes;

public sealed class ProcessService
{
    private const int MaxPathBufferLength = 32768;

    public IReadOnlyList<ProcessMetadata> ListProcesses()
    {
        var processes = Process.GetProcesses();

        try
        {
            return processes
                .Select(CreateMetadata)
                .OrderBy(process => process.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(process => process.ProcessId)
                .ToArray();
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    public ProcessAttachment AttachForRead(ProcessMetadata process)
    {
        var accessRights = ProcessAccessRights.QueryLimitedInformation |
            ProcessAccessRights.VirtualMemoryRead;
        var handle = OpenProcessOrThrow(process.ProcessId, accessRights);
        var refreshedMetadata = CreateMetadata(process.ProcessId, process.Name);

        return new ProcessAttachment(refreshedMetadata, handle, accessRights);
    }

    public ProcessAttachment AttachForReadWrite(ProcessMetadata process)
    {
        var accessRights = ProcessAccessRights.QueryLimitedInformation |
            ProcessAccessRights.VirtualMemoryRead |
            ProcessAccessRights.VirtualMemoryWrite |
            ProcessAccessRights.VirtualMemoryOperation;
        var handle = OpenProcessOrThrow(process.ProcessId, accessRights);
        var refreshedMetadata = CreateMetadata(process.ProcessId, process.Name);

        return new ProcessAttachment(refreshedMetadata, handle, accessRights);
    }

    private static ProcessMetadata CreateMetadata(Process process)
    {
        var fallbackName = string.IsNullOrWhiteSpace(process.ProcessName)
            ? $"pid-{process.Id}"
            : process.ProcessName;

        return CreateMetadata(process.Id, fallbackName);
    }

    private static ProcessMetadata CreateMetadata(int processId, string fallbackName)
    {
        using var handle = TryOpenProcess(
            processId,
            ProcessAccessRights.QueryLimitedInformation,
            out var openError);

        if (handle is null || handle.IsInvalid)
        {
            return new ProcessMetadata(
                processId,
                fallbackName,
                null,
                ProcessArchitecture.Unknown,
                false,
                FormatWin32Error(openError));
        }

        var path = TryQueryPath(handle);
        var architecture = TryQueryArchitecture(handle);
        var name = TryGetFileName(path) ?? fallbackName;

        return new ProcessMetadata(
            processId,
            name,
            path,
            architecture,
            true,
            null);
    }

    private static SafeProcessHandle OpenProcessOrThrow(
        int processId,
        ProcessAccessRights accessRights)
    {
        var handle = NativeMethods.OpenProcess(accessRights, false, processId);
        if (!handle.IsInvalid)
        {
            return handle;
        }

        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        throw new InvalidOperationException(
            $"Could not open process {processId}: {FormatWin32Error(error)}");
    }

    private static SafeProcessHandle? TryOpenProcess(
        int processId,
        ProcessAccessRights accessRights,
        out int error)
    {
        var handle = NativeMethods.OpenProcess(accessRights, false, processId);
        if (!handle.IsInvalid)
        {
            error = 0;
            return handle;
        }

        error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        return null;
    }

    private static string? TryQueryPath(SafeProcessHandle handle)
    {
        var bufferSize = MaxPathBufferLength;
        var builder = new StringBuilder(bufferSize);

        return NativeMethods.QueryFullProcessImageName(handle, 0, builder, ref bufferSize)
            ? builder.ToString()
            : null;
    }

    private static ProcessArchitecture TryQueryArchitecture(SafeProcessHandle handle)
    {
        try
        {
            if (NativeMethods.IsWow64Process2(handle, out var processMachine, out var nativeMachine))
            {
                var effectiveMachine = processMachine == NativeMethods.ImageFileMachineUnknown
                    ? nativeMachine
                    : processMachine;

                return FromMachine(effectiveMachine);
            }
        }
        catch (EntryPointNotFoundException)
        {
            // Fall back for older Windows builds.
        }

        try
        {
            if (NativeMethods.IsWow64Process(handle, out var isWow64))
            {
                if (!Environment.Is64BitOperatingSystem)
                {
                    return ProcessArchitecture.X86;
                }

                if (isWow64)
                {
                    return ProcessArchitecture.X86;
                }

                return RuntimeInformation.OSArchitecture == Architecture.Arm64
                    ? ProcessArchitecture.Arm64
                    : ProcessArchitecture.X64;
            }
        }
        catch (EntryPointNotFoundException)
        {
        }

        return ProcessArchitecture.Unknown;
    }

    private static ProcessArchitecture FromMachine(ushort machine)
    {
        return machine switch
        {
            NativeMethods.ImageFileMachineI386 => ProcessArchitecture.X86,
            NativeMethods.ImageFileMachineAmd64 => ProcessArchitecture.X64,
            NativeMethods.ImageFileMachineArm64 => ProcessArchitecture.Arm64,
            _ => ProcessArchitecture.Unknown
        };
    }

    private static string? TryGetFileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return System.IO.Path.GetFileName(path);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string FormatWin32Error(int error)
    {
        return error == 0
            ? "Unavailable"
            : new Win32Exception(error).Message;
    }
}
