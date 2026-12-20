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
}