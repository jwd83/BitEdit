using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using BitEdit.Core.Memory;
using BitEdit.Core.Persistence;
using BitEdit.Core.Processes;
using BitEdit.Core.Scans;
using BitEdit.Core.Watches;

internal static class Program
{
    private static readonly List<string> Failures = [];

    private static async Task<int> Main()
    {
        Run("value parsing and formatting", TestValueParsingAndFormatting);
        Run("project store round trip", TestProjectStoreRoundTrip);
        Run("settings clamp", TestSettingsClamp);
        await RunAsync("test target read/write integration", TestTargetReadWriteIntegrationAsync);

        if (Failures.Count == 0)
        {
            Console.WriteLine("All BitEdit tests passed.");
            return 0;
        }

        Console.Error.WriteLine($"{Failures.Count} test(s) failed:");
        foreach (var failure in Failures)
        {
            Console.Error.WriteLine(failure);
        }

        return 1;
    }

    private static void TestValueParsingAndFormatting()
    {
        AssertEqual("123456", ScanValueType.Int32.FormatBytes(ScanValueType.Int32.ParseBytes("123456")));
        AssertEqual("9876.5", ScanValueType.Float64.FormatBytes(ScanValueType.Float64.ParseBytes("9876.5")));
        AssertEqual(8, ScanValueType.UInt64.ParseBytes("123").Length);
    }

    private static void TestProjectStoreRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bitedit-{Guid.NewGuid():N}.bitedit.json");
        try
        {
            var entry = new WatchEntry("Score", 0x1234, ScanValueType.Int32, ScanValueType.Int32.ParseBytes("50"));
            entry.SetFrozenValue(ScanValueType.Int32.ParseBytes("50"));
            var project = BitEditProject.Create(
                new ProcessMetadata(42, "target.exe", @"C:\Tools\target.exe", ProcessArchitecture.X64, true, null),
                new AppSettings { WatchPollIntervalMilliseconds = 100 },
                [entry]);

            var store = new ProjectStore();
            store.Save(path, project);
            var loaded = store.Load(path);

            AssertEqual(BitEditProject.CurrentVersion, loaded.Version);
            AssertEqual("target.exe", loaded.Target?.ProcessName);
            AssertEqual(100, loaded.Settings.WatchPollIntervalMilliseconds);
            AssertEqual(1, loaded.WatchEntries.Count);
            AssertEqual("Score", loaded.WatchEntries[0].Label);
            AssertEqual("32000000", loaded.WatchEntries[0].FrozenValueHex);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static void TestSettingsClamp()
    {
        var settings = new AppSettings { WatchPollIntervalMilliseconds = 1 }.Normalize();
        AssertEqual(AppSettings.MinWatchPollIntervalMilliseconds, settings.WatchPollIntervalMilliseconds);

        settings = new AppSettings { WatchPollIntervalMilliseconds = 999999 }.Normalize();
        AssertEqual(AppSettings.MaxWatchPollIntervalMilliseconds, settings.WatchPollIntervalMilliseconds);
    }

    private static async Task TestTargetReadWriteIntegrationAsync()
    {
        var targetPath = FindTestTargetPath();
        var process = StartTestTarget(targetPath);
        try
        {
            var header = await ReadLineWithTimeoutAsync(process, TimeSpan.FromSeconds(5));
            var values = ParseTargetHeader(header);
            using var attachment = new ProcessService().AttachForReadWrite(
                new ProcessMetadata(
                    process.Id,
                    Path.GetFileName(targetPath),
                    targetPath,
                    ProcessArchitecture.X64,
                    true,
                    null));

            var reader = new MemoryReader();
            var writer = new MemoryWriter(reader);
            var watchList = new WatchList(reader, writer);
            var stableDouble = reader.TryReadExact(attachment.Handle, values["float64"], ScanValueType.Float64.ByteWidth());
            AssertEqual("9876.5", ScanValueType.Float64.FormatBytes(stableDouble ?? []));

            var entry = new WatchEntry("Writable", values["uint64"], ScanValueType.UInt64);
            var writeResult = watchList.WriteValue(attachment.Handle, entry, "123456789");
            Assert(writeResult.Succeeded, writeResult.Message);
            AssertEqual("123456789", entry.CurrentValueDisplay);
        }
        finally
        {
            if (!process.HasExited)
            {
                await process.StandardInput.WriteLineAsync("exit");
                if (!process.WaitForExit(2000))
                {
                    process.Kill(entireProcessTree: true);
                }
            }

            process.Dispose();
        }
    }

    private static Process StartTestTarget(string targetPath)
    {
        var startInfo = new ProcessStartInfo(targetPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start test target.");
    }

    private static string FindTestTargetPath()
    {
        var overridePath = Environment.GetEnvironmentVariable("BITEDIT_TEST_TARGET_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
        {
            return overridePath;
        }

        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "BitEdit.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new FileNotFoundException("Could not locate repository root.");
        }

        return Directory
            .EnumerateFiles(directory.FullName, "BitEdit.TestTarget.exe", SearchOption.AllDirectories)
            .Where(path => path.Contains($"{Path.DirectorySeparatorChar}BitEdit.TestTarget{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault()
            ?? throw new FileNotFoundException("Build BitEdit.TestTarget before running integration tests.");
    }

    private static async Task<string> ReadLineWithTimeoutAsync(Process process, TimeSpan timeout)
    {
        using var cancellationTokenSource = new CancellationTokenSource(timeout);
        return await process.StandardOutput.ReadLineAsync(cancellationTokenSource.Token)
            ?? throw new InvalidOperationException("Test target exited before writing its header.");
    }

    private static Dictionary<string, ulong> ParseTargetHeader(string header)
    {
        var matches = Regex.Matches(header, @"(?<key>base|int32|float32|float64|uint64|bytes)=0x(?<value>[0-9A-Fa-f]+)");
        var values = matches.ToDictionary(
            match => match.Groups["key"].Value,
            match => ulong.Parse(match.Groups["value"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

        if (!values.ContainsKey("float64") || !values.ContainsKey("uint64"))
        {
            throw new FormatException($"Unexpected test target header: {header}");
        }

        return values;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception ex)
        {
            Failures.Add($"{name}: {ex.Message}");
        }
    }

    private static async Task RunAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception ex)
        {
            Failures.Add($"{name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertEqual<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
        }
    }
}
