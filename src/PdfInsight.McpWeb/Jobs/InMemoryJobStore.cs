using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace PdfInsight.McpWeb.Jobs;

/// <summary>
/// In-memory store for asynchronous parsing jobs. Jobs are tracked by ID and
/// can be queried for status. Completed jobs are kept for a TTL period.
/// </summary>
public sealed class InMemoryJobStore : IJobStore
{
    private readonly ConcurrentDictionary<string, JobRecord> _jobs = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cancellations = new();
    private readonly TimeSpan _ttl;
    private readonly int _maxConcurrentJobs;
    private readonly Timer _cleanupTimer;

    public InMemoryJobStore(IOptions<JobStoreOptions> options)
    {
        var value = options.Value;
        _ttl = value.TtlMinutes <= 0 ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(value.TtlMinutes);
        _maxConcurrentJobs = value.MaxConcurrentJobs <= 0 ? 10 : value.MaxConcurrentJobs;

        // Periodic cleanup of expired jobs
        _cleanupTimer = new Timer(_ => Cleanup(), null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
    }

    /// <summary>Creates a new job and returns its ID.</summary>
    public string CreateJob()
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var job = new JobRecord
        {
            Id = id,
            Status = JobStatus.Queued,
            CreatedAt = DateTime.UtcNow,
        };

        _jobs[id] = job;
        return id;
    }

    /// <summary>Updates the job status.</summary>
    public void UpdateStatus(string jobId, JobStatus status, string? message = null, string? error = null)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.Status = status;
            job.Message = message;
            job.Error = error;

            if (status == JobStatus.Running && job.StartedAt is null)
            {
                job.StartedAt = DateTime.UtcNow;
            }
            else if (status is JobStatus.Completed or JobStatus.Failed or JobStatus.Cancelled)
            {
                job.CompletedAt = DateTime.UtcNow;
            }
        }
    }

    /// <summary>Updates the job progress.</summary>
    public void UpdateProgress(string jobId, int pagesProcessed, int pagesTotal, string? message = null)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.PagesProcessed = pagesProcessed;
            job.PagesTotal = pagesTotal;
            job.Message = message;
        }
    }

    /// <summary>Sets the result path and SHA1 for a completed job.</summary>
    public void SetResult(string jobId, string resultPath, string? resultSha1)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.ResultPath = resultPath;
            job.ResultSha1 = resultSha1;
        }
    }

    /// <summary>Gets a job by ID.</summary>
    public JobRecord? GetJob(string jobId)
    {
        return _jobs.TryGetValue(jobId, out var job) ? job : null;
    }

    /// <summary>Gets all jobs, ordered by creation time (newest first).</summary>
    public IEnumerable<JobRecord> GetAllJobs()
    {
        return _jobs.Values
            .Where(job => IsJobActive(job))
            .OrderByDescending(job => job.CreatedAt);
    }

    /// <summary>Registers a cancellation token source for a job.</summary>
    public void RegisterCancellation(string jobId, CancellationTokenSource cts)
    {
        _cancellations[jobId] = cts;
    }

    /// <summary>Cancels a job.</summary>
    public bool CancelJob(string jobId)
    {
        if (_cancellations.TryGetValue(jobId, out var cts))
        {
            cts.Cancel();
            UpdateStatus(jobId, JobStatus.Cancelled, "Cancelled by user");
            return true;
        }
        return false;
    }

    /// <summary>Removes expired jobs.</summary>
    public void Cleanup()
    {
        var cutoff = DateTime.UtcNow - _ttl;
        var expired = _jobs.Values
            .Where(job => job.CompletedAt.HasValue && job.CompletedAt < cutoff)
            .ToList();

        foreach (var job in expired)
        {
            _jobs.TryRemove(job.Id, out _);
            _cancellations.TryRemove(job.Id, out _);
        }
    }

    /// <summary>Gets the number of active (queued or running) jobs.</summary>
    public int GetActiveJobCount()
    {
        return _jobs.Values.Count(job => job.Status is JobStatus.Queued or JobStatus.Running);
    }

    /// <summary>Checks if a new job can be started (respects max concurrent limit).</summary>
    public bool CanStartNewJob()
    {
        return GetActiveJobCount() < _maxConcurrentJobs;
    }

    private bool IsJobActive(JobRecord job)
    {
        // Keep jobs that are still active or completed within TTL
        if (job.Status is JobStatus.Queued or JobStatus.Running)
        {
            return true;
        }

        if (job.CompletedAt.HasValue)
        {
            return DateTime.UtcNow - job.CompletedAt.Value <= _ttl;
        }

        return false;
    }
}

/// <summary>Interface for job storage.</summary>
public interface IJobStore
{
    string CreateJob();
    void UpdateStatus(string jobId, JobStatus status, string? message = null, string? error = null);
    void UpdateProgress(string jobId, int pagesProcessed, int pagesTotal, string? message = null);
    void SetResult(string jobId, string resultPath, string? resultSha1);
    JobRecord? GetJob(string jobId);
    IEnumerable<JobRecord> GetAllJobs();
    void RegisterCancellation(string jobId, CancellationTokenSource cts);
    bool CancelJob(string jobId);
    void Cleanup();
    int GetActiveJobCount();
    bool CanStartNewJob();
}

/// <summary>Configuration options for the job store.</summary>
public sealed class JobStoreOptions
{
    public const string SectionName = "Jobs";

    /// <summary>Maximum number of concurrent jobs (queued or running).</summary>
    public int MaxConcurrentJobs { get; set; } = 10;

    /// <summary>TTL for completed jobs in minutes.</summary>
    public int TtlMinutes { get; set; } = 60;
}