using Microsoft.Extensions.Logging.Abstractions;
using PdfInsight.Core.Batch;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for batch processor (stage 12.4).
/// </summary>
public class BatchProcessorTests
{
    [Fact]
    public void BatchOptions_DefaultValues()
    {
        var options = new BatchOptions();

        Assert.Equal(4, options.MaxParallelFiles);
        Assert.Null(options.OutputDirectory);
        Assert.Null(options.FilePattern);
        Assert.False(options.Recursive);
        Assert.True(options.ContinueOnError);
    }

    [Fact]
    public void BatchResult_Properties()
    {
        var result = new BatchResult
        {
            FilePath = "/test.pdf",
            Success = true,
            TimeMs = 100
        };

        Assert.Equal("/test.pdf", result.FilePath);
        Assert.True(result.Success);
        Assert.Equal(100, result.TimeMs);
        Assert.Null(result.Error);
    }

    [Fact]
    public void BatchSummary_InitialValues()
    {
        var summary = new BatchSummary();

        Assert.Equal(0, summary.TotalFiles);
        Assert.Equal(0, summary.SuccessCount);
        Assert.Equal(0, summary.FailureCount);
        Assert.Equal(0, summary.TotalTimeMs);
        Assert.Empty(summary.Results);
    }

    [Fact]
    public async Task BatchProcessor_NonexistentDirectory_ThrowsException()
    {
        // Just test that the exception is thrown, don't need a full pipeline
        var processor = new BatchProcessor(null!, NullLogger<BatchProcessor>.Instance);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => processor.ProcessDirectoryAsync("/nonexistent/directory"));
    }

    [Fact]
    public async Task BatchProcessor_EmptyDirectory_ReturnsEmptySummary()
    {
        var tempDir = Path.GetTempPath();
        
        // Just test that empty directory returns empty summary
        var processor = new BatchProcessor(null!, NullLogger<BatchProcessor>.Instance);
        var summary = await processor.ProcessDirectoryAsync(tempDir, new BatchOptions { FilePattern = "nonexistent_*.pdf" });

        Assert.Equal(0, summary.TotalFiles);
        Assert.Equal(0, summary.SuccessCount);
        Assert.Equal(0, summary.FailureCount);
    }
}