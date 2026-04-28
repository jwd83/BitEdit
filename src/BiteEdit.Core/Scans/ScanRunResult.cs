namespace BiteEdit.Core.Scans;

public sealed record ScanRunResult(
    IReadOnlyList<ScanResult> Results,
    bool ResultLimitReached);
