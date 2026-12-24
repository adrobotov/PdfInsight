namespace PdfInsight.Core.Rendering;

public sealed class RenderingOptions
{
    /// <summary>Full path or executable name of pdftoppm (Poppler).</summary>
    public string PopplerPath { get; set; } = "pdftoppm";

    /// <summary>Render resolution for VLM input.</summary>
    public int Dpi { get; set; } = 150;

    /// <summary>Upper bound for one pdftoppm invocation.</summary>
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Directory for temporary PNGs; null = system temp.</summary>
    public string? TempDirectory { get; set; }

    /// <summary>
    /// Maximum number of concurrent pdftoppm renders across the application (CORE-17).
    /// Each render is a separate process that can use significant CPU/RAM.
    /// </summary>
    public int MaxParallelRender { get; set; } = 2;

    /// <summary>Maximum number of region PNGs kept in the temp directory (CORE-17).</summary>
    public int TempPngMaxFiles { get; set; } = 200;

    /// <summary>Maximum total size of region PNGs kept in the temp directory, in megabytes (CORE-17).</summary>
    public long TempPngMaxTotalMb { get; set; } = 256;

    /// <summary>Region PNG time-to-live in hours; 0 disables expiry (CORE-17).</summary>
    public int TempPngTtlHours { get; set; } = 24;
}