using BitEdit.Core.Processes;

namespace BitEdit.Core.Persistence;

public sealed record ProjectTarget(
    string? ProcessName,
    string? Path,
    ProcessArchitecture Architecture);
