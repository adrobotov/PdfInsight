using PdfInsight.Core.Pipeline;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for VLM usage tracking (stage 10).
/// </summary>
public class VlmUsageTrackerTests
{
    [Fact]
    public void RecordCall_AccumulatesTokens()
    {
        var tracker = new VlmUsageTracker();

        tracker.RecordCall(100, 50, 1000);
        tracker.RecordCall(200, 75, 1500);

        var summary = tracker.CreateSummary(10, 2, 0);

        Assert.Equal(300, summary.VlmInputTokens);
        Assert.Equal(125, summary.VlmOutputTokens);
        Assert.Equal(2500, summary.VlmTimeMs);
        Assert.Equal(2, summary.VlmPagesProcessed);
    }

    [Fact]
    public void RecordCall_HandlesNullTokens()
    {
        var tracker = new VlmUsageTracker();

        tracker.RecordCall(null, null, 1000);
        tracker.RecordCall(100, 50, 1500);

        var summary = tracker.CreateSummary(10, 2, 0);

        Assert.Equal(100, summary.VlmInputTokens);
        Assert.Equal(50, summary.VlmOutputTokens);
        Assert.Equal(2500, summary.VlmTimeMs);
        Assert.Equal(2, summary.VlmPagesProcessed);
    }

    [Fact]
    public void CreateSummary_NoCalls_ReturnsNulls()
    {
        var tracker = new VlmUsageTracker();

        var summary = tracker.CreateSummary(10, 0, 0);

        Assert.Null(summary.VlmInputTokens);
        Assert.Null(summary.VlmOutputTokens);
        Assert.Null(summary.VlmTimeMs);
        Assert.Null(summary.VlmPagesProcessed);
    }

    [Fact]
    public void CreateSummary_PreservesPageCounts()
    {
        var tracker = new VlmUsageTracker();

        tracker.RecordCall(100, 50, 1000);

        var summary = tracker.CreateSummary(8, 2, 1);

        Assert.Equal(8, summary.PagesOk);
        Assert.Equal(2, summary.PagesRepaired);
        Assert.Equal(1, summary.PagesFailed);
    }

    [Fact]
    public void RecordCall_ThreadSafety()
    {
        var tracker = new VlmUsageTracker();
        var tasks = new List<Task>();

        // Simulate concurrent calls from multiple threads
        for (var i = 0; i < 10; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                tracker.RecordCall(100, 50, 100);
            }));
        }

        Task.WaitAll(tasks.ToArray());

        var summary = tracker.CreateSummary(10, 10, 0);

        Assert.Equal(1000, summary.VlmInputTokens);
        Assert.Equal(500, summary.VlmOutputTokens);
        Assert.Equal(1000, summary.VlmTimeMs);
        Assert.Equal(10, summary.VlmPagesProcessed);
    }
}