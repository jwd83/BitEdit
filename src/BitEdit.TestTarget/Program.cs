using System.Globalization;
using System.Runtime.InteropServices;

internal static class Program
{
    private const int Int32Offset = 0;
    private const int Float32Offset = 8;
    private const int Float64Offset = 16;
    private const int UInt64Offset = 24;
    private const int BytesOffset = 40;
    private const int AllocationSize = 64;

    private static readonly byte[] KnownBytes = [0x42, 0x49, 0x54, 0x45, 0x44, 0x49, 0x54];
    private static unsafe byte* _baseAddress;
    private static volatile bool _running = true;

    private static async Task Main()
    {
        unsafe
        {
            _baseAddress = (byte*)NativeMemory.AllocZeroed((nuint)AllocationSize);
        }
        try
        {
            WriteInitialValues();
            Console.WriteLine(CreateHeader());
            Console.Out.Flush();

            var worker = Task.Run(UpdateChangingValues);
            await ReadCommandsAsync();
            _running = false;
            await worker;
        }
        finally
        {
            unsafe
            {
                NativeMemory.Free(_baseAddress);
            }
        }
    }

    private static unsafe string CreateHeader()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"BITEDIT_TARGET pid={Environment.ProcessId} base=0x{(ulong)_baseAddress:X16} int32=0x{(ulong)(_baseAddress + Int32Offset):X16} float32=0x{(ulong)(_baseAddress + Float32Offset):X16} float64=0x{(ulong)(_baseAddress + Float64Offset):X16} uint64=0x{(ulong)(_baseAddress + UInt64Offset):X16} bytes=0x{(ulong)(_baseAddress + BytesOffset):X16}");
    }

    private static unsafe void WriteInitialValues()
    {
        *(int*)(_baseAddress + Int32Offset) = 123456;
        *(float*)(_baseAddress + Float32Offset) = 12.5f;
        *(double*)(_baseAddress + Float64Offset) = 9876.5d;
        *(ulong*)(_baseAddress + UInt64Offset) = 0x1122334455667788UL;

        for (var index = 0; index < KnownBytes.Length; index++)
        {
            *(_baseAddress + BytesOffset + index) = KnownBytes[index];
        }
    }

    private static async Task UpdateChangingValues()
    {
        var tick = 0;
        while (_running)
        {
            unsafe
            {
                *(int*)(_baseAddress + Int32Offset) = 123456 + tick;
                *(float*)(_baseAddress + Float32Offset) = 12.5f + tick;
            }

            tick++;
            await Task.Delay(250);
        }
    }

    private static async Task ReadCommandsAsync()
    {
        while (_running)
        {
            var line = await Console.In.ReadLineAsync();
            if (line is null || line.Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (line.StartsWith("set-u64 ", StringComparison.OrdinalIgnoreCase) &&
                ulong.TryParse(
                    line["set-u64 ".Length..],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var value))
            {
                unsafe
                {
                    *(ulong*)(_baseAddress + UInt64Offset) = value;
                }

                Console.WriteLine($"uint64={value}");
                Console.Out.Flush();
            }
            else if (line.Equals("read", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(ReadValues());
                Console.Out.Flush();
            }
        }
    }

    private static unsafe string ReadValues()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"int32={*(int*)(_baseAddress + Int32Offset)} float32={*(float*)(_baseAddress + Float32Offset):G9} float64={*(double*)(_baseAddress + Float64Offset):G17} uint64={*(ulong*)(_baseAddress + UInt64Offset)}");
    }
}
