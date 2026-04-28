namespace BiteEdit.Core.Scans;

public sealed record ScanProgress(
    int RegionsScanned,
    int TotalRegions,
    ulong BytesScanned,
    int MatchesFound);
