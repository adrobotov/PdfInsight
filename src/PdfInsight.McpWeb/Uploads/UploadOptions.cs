namespace PdfInsight.McpWeb.Uploads;

/// <summary>
/// WEB-7: bounds for the HTTP upload endpoint — a single file size, a total store
/// size and a TTL for the temporary directory.
/// </summary>
public sealed class UploadOptions
{
    public const string SectionName = "Uploads";

    /// <summary>Maximum size of a single uploaded PDF, in megabytes.</summary>
    public int MaxFileSizeMb { get; set; } = 10;

    /// <summary>Maximum total size of all stored uploads, in megabytes.</summary>
    public int MaxTotalSizeMb { get; set; } = 256;

    /// <summary>Lifetime of an upload before it is cleaned up.</summary>
    public int TtlHours { get; set; } = 1;

    /// <summary>Directory for uploaded files; defaults to a per-process temp directory.</summary>
    public string? Directory { get; set; }
}