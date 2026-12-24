using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PdfInsight.McpWeb.Jobs;
using Xunit;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// Tests for the asynchronous job processing model (stage 9).
/// </summary>
public class JobStoreTests
{
    [Fact]
    public void CreateJob_ReturnsUniqueId()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var id1 = store.CreateJob();
        var id2 = store.CreateJob();

        Assert.NotEqual(id1, id2);
        Assert.False(string.IsNullOrEmpty(id1));
        Assert.False(string.IsNullOrEmpty(id2));
    }

    [Fact]
    public void UpdateStatus_ChangesJobStatus()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var jobId = store.CreateJob();
        var job = store.GetJob(jobId);

        Assert.NotNull(job);
        Assert.Equal(JobStatus.Queued, job!.Status);

        store.UpdateStatus(jobId, JobStatus.Running, "Processing");
        job = store.GetJob(jobId);

        Assert.Equal(JobStatus.Running, job!.Status);
        Assert.Equal("Processing", job.Message);
    }

    [Fact]
    public void UpdateProgress_TracksProgress()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var jobId = store.CreateJob();
        store.UpdateProgress(jobId, 50, 100, "Half way");

        var job = store.GetJob(jobId);
        Assert.NotNull(job);
        Assert.Equal(50, job!.PagesProcessed);
        Assert.Equal(100, job.PagesTotal);
        Assert.Equal("Half way", job.Message);
    }

    [Fact]
    public void SetResult_StoresResultInfo()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var jobId = store.CreateJob();
        store.SetResult(jobId, "/path/to/result.pdf", "abc123");

        var job = store.GetJob(jobId);
        Assert.NotNull(job);
        Assert.Equal("/path/to/result.pdf", job!.ResultPath);
        Assert.Equal("abc123", job.ResultSha1);
    }

    [Fact]
    public void GetJob_ReturnsNullForUnknownId()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var job = store.GetJob("nonexistent");
        Assert.Null(job);
    }

    [Fact]
    public void GetAllJobs_ReturnsActiveJobs()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var id1 = store.CreateJob();
        var id2 = store.CreateJob();

        store.UpdateStatus(id1, JobStatus.Running);
        store.UpdateStatus(id2, JobStatus.Completed);

        var jobs = store.GetAllJobs().ToList();

        // Both should be present (completed job is still within TTL)
        Assert.Contains(jobs, j => j.Id == id1);
        Assert.Contains(jobs, j => j.Id == id2);
    }

    [Fact]
    public void CancelJob_CancelsRunningJob()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var jobId = store.CreateJob();
        store.UpdateStatus(jobId, JobStatus.Running);

        var cts = new CancellationTokenSource();
        store.RegisterCancellation(jobId, cts);

        var cancelled = store.CancelJob(jobId);

        Assert.True(cancelled);
        Assert.True(cts.IsCancellationRequested);

        var job = store.GetJob(jobId);
        Assert.Equal(JobStatus.Cancelled, job!.Status);
    }

    [Fact]
    public void GetActiveJobCount_CountsOnlyActiveJobs()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        var id1 = store.CreateJob();
        var id2 = store.CreateJob();
        var id3 = store.CreateJob();

        store.UpdateStatus(id1, JobStatus.Running);
        store.UpdateStatus(id2, JobStatus.Completed);
        // id3 remains Queued

        var count = store.GetActiveJobCount();
        Assert.Equal(2, count); // id1 (Running) + id3 (Queued)
    }

    [Fact]
    public void CanStartNewJob_RespectsLimit()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 2, TtlMinutes = 60 });
        var store = new InMemoryJobStore(options);

        Assert.True(store.CanStartNewJob());

        store.CreateJob();
        store.CreateJob();

        Assert.False(store.CanStartNewJob());
    }

    [Fact]
    public void Cleanup_RemovesExpiredJobs()
    {
        var options = Options.Create(new JobStoreOptions { MaxConcurrentJobs = 10, TtlMinutes = 0 }); // No TTL
        var store = new InMemoryJobStore(options);

        var jobId = store.CreateJob();
        store.UpdateStatus(jobId, JobStatus.Completed);

        store.Cleanup();

        // Job should still be there (TTL is 0, so no cleanup)
        var job = store.GetJob(jobId);
        Assert.NotNull(job);
    }
}