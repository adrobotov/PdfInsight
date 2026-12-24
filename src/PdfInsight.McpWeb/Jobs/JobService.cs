using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Pipeline;
using PdfInsight.McpTools;

namespace PdfInsight.McpWeb.Jobs;

/// <summary>
/// Service for managing asynchronous parsing jobs. Jobs run in the background
/// and can be queried for status by ID.
/// </summary>
public sealed class JobService
{
    private readonly IJobStore _store;
    private readonly PdfParsePipeline _pipeline;
    private readonly ILogger<JobService> _logger;

    public JobService(IJobStore store, PdfParsePipeline pipeline, ILogger<JobService> logger)
    {
        _store = store;
        _pipeline = pipeline;
        _logger = logger;
    }

    /// <summary>
    /// Starts a new parsing job and returns immediately with the job ID.
    /// The job runs in the background.
    /// </summary>
    public async Task<string> StartJobAsync(
        string path,
        string mode = "fast",
        string? pages = null,
        CancellationToken cancellationToken = default)
    {
        if (!_store.CanStartNewJob())
        {
            throw new InvalidOperationException(
                $"Maximum concurrent jobs limit reached. Try again later.");
        }

        var jobId = _store.CreateJob();
        _store.UpdateStatus(jobId, JobStatus.Queued, "Job queued");

        _logger.LogInformation("Job {JobId} created for {Path}", jobId, path);

        // Run the job in the background
        _ = Task.Run(async () => await RunJobAsync(jobId, path, mode, pages, cancellationToken), cancellationToken);

        return jobId;
    }

    /// <summary>
    /// Gets the status of a job.
    /// </summary>
    public JobRecord? GetJob(string jobId) => _store.GetJob(jobId);

    /// <summary>
    /// Gets all jobs.
    /// </summary>
    public IEnumerable<JobRecord> GetAllJobs() => _store.GetAllJobs();

    /// <summary>
    /// Cancels a running job.
    /// </summary>
    public bool CancelJob(string jobId)
    {
        var cancelled = _store.CancelJob(jobId);
        if (cancelled)
        {
            _logger.LogInformation("Job {JobId} cancelled", jobId);
        }
        return cancelled;
    }

    /// <summary>
    /// Runs the actual parsing job.
    /// </summary>
    private async Task RunJobAsync(
        string jobId,
        string path,
        string mode,
        string? pages,
        CancellationToken cancellationToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _store.RegisterCancellation(jobId, cts);

        try
        {
            _store.UpdateStatus(jobId, JobStatus.Running, "Starting");

            // Create a progress reporter that updates the job store
            var progress = new Progress<PipelineProgress>(report =>
            {
                _store.UpdateProgress(jobId, report.Current, report.Total, report.Message);
            });

            var result = await _pipeline.ParseAsync(
                path,
                mode,
                pages,
                progress,
                cts.Token);

            _store.UpdateStatus(jobId, JobStatus.Completed, "Completed");
            _store.SetResult(jobId, result.File, result.Sha1);

            _logger.LogInformation("Job {JobId} completed successfully", jobId);
        }
        catch (OperationCanceledException)
        {
            _store.UpdateStatus(jobId, JobStatus.Cancelled, "Cancelled");
            _logger.LogInformation("Job {JobId} was cancelled", jobId);
        }
        catch (Exception ex)
        {
            _store.UpdateStatus(jobId, JobStatus.Failed, error: ex.Message);
            _logger.LogError(ex, "Job {JobId} failed", jobId);
        }
        finally
        {
            cts.Dispose();
        }
    }
}