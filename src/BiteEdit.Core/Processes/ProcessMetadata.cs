namespace BiteEdit.Core.Processes;

public sealed record ProcessMetadata(
    int ProcessId,
    string Name,
    string? Path,
    ProcessArchitecture Architecture,
    bool CanQuery,
    string? QueryError)
{
    public string DisplayName => $"{Name} ({ProcessId})";

    public string PathDisplay => string.IsNullOrWhiteSpace(Path) ? "Unavailable" : Path;

    public string ArchitectureDisplay => Architecture switch
    {
        ProcessArchitecture.X86 => "x86",
        ProcessArchitecture.X64 => "x64",
        ProcessArchitecture.Arm64 => "ARM64",
        _ => "Unknown"
    };

    public string QueryStatusDisplay => CanQuery ? "Queryable" : QueryError ?? "Unavailable";
}
