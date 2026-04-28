namespace BiteEdit.Core.Scans;

public static class ScanModeExtensions
{
    public static string DisplayName(this ScanMode mode)
    {
        return mode switch
        {
            ScanMode.Exact => "Exact value",
            ScanMode.Unknown => "Unknown initial value",
            ScanMode.Changed => "Changed",
            ScanMode.Unchanged => "Unchanged",
            ScanMode.Increased => "Increased",
            ScanMode.Decreased => "Decreased",
            _ => mode.ToString()
        };
    }

    public static bool CanRunAsFirstScan(this ScanMode mode)
    {
        return mode is ScanMode.Exact or ScanMode.Unknown;
    }

    public static bool CanRunAsNextScan(this ScanMode mode)
    {
        return mode is ScanMode.Exact or
            ScanMode.Changed or
            ScanMode.Unchanged or
            ScanMode.Increased or
            ScanMode.Decreased;
    }

    public static bool RequiresValue(this ScanMode mode)
    {
        return mode is ScanMode.Exact;
    }
}
