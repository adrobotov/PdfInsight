using Microsoft.Extensions.Logging;
using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.Core.Batch;

/// <summary>
/// Configuration for batch processing.
/// </summary>
public sealed class BatchOptions
{
    /// <summary>Maximum number of concurrent file processing tasks.</summary>
    public int MaxParallelFiles { get; set; } = 4;

    /// <summary>Output directory for results. Null = no output files written.</summary>
    public string? OutputDirectory { get; set; }

    /// <summary>File extension filter (e.g., "*.pdf"). Null = all files.</summary>
    public string? FilePattern { get; set; }

    /// <summary>Whether to recurse into subdirectories.</summary>
    public bool Recursive { get; set; }

    /// <summary>Whether to continue on individual file errors.</summary>
    public bool ContinueOnError { get; set; } = true;
}

/// <summary>
/// Result of batch processing a single file.
/// </summary>
public sealed class BatchResult
{
    /// <summary>Source file path.</summary>
    public required string FilePath { get; init; }

    /// <summary>Whether processing succeeded.</summary>
    public required bool Success { get; init; }

    /// <summary>Parsed summary (if successful).</summary>
    public ParseSummary? Summary { get; init; }

    /// <summary>Error message (if failed).</summary>
    public string? Error { get; init; }

    /// <summary>Processing time in milliseconds.</summary>
    public long TimeMs { get; init; }
}

/// <summary>
/// Aggregated results of a batch operation.
/// </summary>
public sealed class BatchSummary
{
    /// <summary>Total files processed.</summary>
    public int TotalFiles { get; set; }

    /// <summary>Files processed successfully.</summary>
    public int SuccessCount { get; set; }

    /// <summary>Files that failed.</summary>
    public int FailureCount { get; set; }

    /// <summary>Total processing time in milliseconds.</summary>
    public long TotalTimeMs { get; set; }

    /// <summary>Individual file results.</summary>
    public List<BatchResult> Results { get; } = [];
}

/// <summary>
/// Service for batch processing PDF files in directories.
/// </summary>
public sealed class BatchProcessor(
    PdfParsePipeline pipeline,
    ILogger<BatchProcessor> logger)
{
    /// <summary>
    /// Processes all PDF files in a directory.
    /// </summary>
    public async Task<BatchSummary> ProcessDirectoryAsync(
        string directory,
        BatchOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new BatchOptions();

        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"Directory not found: {directory}");
        }

        var searchOption = options.Recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var pattern = options.FilePattern ?? "*.pdf";

        var files = Directory.GetFiles(directory, pattern, searchOption);
        logger.LogInformation("Found {Count} files to process in {Directory}", files.Length, directory);

        var summary = new BatchSummary
        {
            TotalFiles = files.Length
        };

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        await Parallel.ForEachAsync(
            files,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = options.MaxParallelFiles,
                CancellationToken = cancellationToken
            },
            async (file, token) =>
            {
                var result = await ProcessFileAsync(file, token);
                
                lock (summary.Results)
                {
                    summary.Results.Add(result);
                    if (result.Success)
                    {
                        summary.SuccessCount++;
                    }
                    else
                    {
                        summary.FailureCount++;
                    }
                }

                if (!result.Success && !options.ContinueOnError)
                {
                    throw new InvalidOperationException($"File processing failed: {file}");
                }
            });

        stopwatch.Stop();
        summary.TotalTimeMs = stopwatch.ElapsedMilliseconds;

        logger.LogInformation(
            "Batch processing completed: {Success}/{Total} files succeeded in {TimeMs}ms",
            summary.SuccessCount, summary.TotalFiles, summary.TotalTimeMs);

        return summary;
    }

    /// <summary>
    /// Processes a single file.
    /// </summary>
    private async Task<BatchResult> ProcessFileAsync(string filePath, CancellationToken cancellationToken)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            var result = await pipeline.ParseAsync(filePath, cancellationToken: cancellationToken);
            stopwatch.Stop();

            return new BatchResult
            {
                FilePath = filePath,
                Success = true,
                Summary = result.Summary,
                TimeMs = stopwatch.ElapsedMilliseconds
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            logger.LogWarning(ex, "Failed to process file: {Path}", filePath);

            return new BatchResult
            {
                FilePath = filePath,
                Success = false,
                Error = ex.Message,
                TimeMs = stopwatch.ElapsedMilliseconds
            };
        }
    }
}