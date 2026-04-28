using BitEdit.Core.Processes;
using BitEdit.Core.Watches;

namespace BitEdit.Core.Persistence;

public sealed record BitEditProject(
    int Version,
    ProjectTarget? Target,
    AppSettings Settings,
    IReadOnlyList<WatchEntrySnapshot> WatchEntries)
{
    public const int CurrentVersion = 1;

    public static BitEditProject Create(
        ProcessMetadata? target,
        AppSettings settings,
        IEnumerable<WatchEntry> watchEntries)
    {
        return new BitEditProject(
            CurrentVersion,
            target is null
                ? null
                : new ProjectTarget(target.Name, target.Path, target.Architecture),
            settings.Normalize(),
            watchEntries.Select(WatchEntrySnapshot.FromWatchEntry).ToArray());
    }
}
