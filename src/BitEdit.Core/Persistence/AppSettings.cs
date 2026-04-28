namespace BitEdit.Core.Persistence;

public sealed record AppSettings
{
    public const int DefaultWatchPollIntervalMilliseconds = 250;
    public const int MinWatchPollIntervalMilliseconds = 50;
    public const int MaxWatchPollIntervalMilliseconds = 5000;

    public int WatchPollIntervalMilliseconds { get; init; } =
        DefaultWatchPollIntervalMilliseconds;

    public AppSettings Normalize()
    {
        return this with
        {
            WatchPollIntervalMilliseconds = Math.Clamp(
                WatchPollIntervalMilliseconds,
                MinWatchPollIntervalMilliseconds,
                MaxWatchPollIntervalMilliseconds)
        };
    }
}
