namespace PdfInsight.McpWeb.Jobs;

/// <summary>Status of an asynchronous parsing job.</summary>
public enum JobStatus
{
    /// <summary>Job is queued and waiting to start.</summary>
    Queued,

    /// <summary>Job is currently being processed.</summary>
    Running,

    /// <summary>Job completed successfully.</summary>
    Completed,

    /// <summary>Job failed with an error.</summary>
    Failed,

    /// <summary>Job was cancelled by the client.</summary>
    Cancelled,
}

/// <summary>Record of an asynchronous parsing job.</summary>
public sealed record JobRecord
{
    /// <summary>Unique job identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Current status.</summary>
    public required JobStatus Status { get; set; }

    /// <summary>Progress: pages processed so far.</summary>
    public int PagesProcessed { get; set; }

    /// <summary>Progress: total pages to process.</summary>
    public int PagesTotal { get; set; }

    /// <summary>Progress message (e.g., "Scored page 42").</summary>
    public string? Message { get; set; }

    /// <summary>When the job was created.</summary>
    public required DateTime CreatedAt { get; init; }

    /// <summary>When the job started processing (null if not started).</summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>When the job finished (null if not finished).</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Error message if the job failed.</summary>
    public string? Error { get; set; }

    /// <summary>Path to the result PDF (if completed).</summary>
    public string? ResultPath { get; set; }

    /// <summary>SHA1 of the result (if completed).</summary>
    public string? ResultSha1 { get; set; }
}