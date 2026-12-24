using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.McpTools;
using PdfInsight.McpWeb.Jobs;

namespace PdfInsight.McpWeb.Mcp;

[McpServerToolType]
public sealed class JobsTool(JobService jobs)
{
    [McpServerTool(Name = "start_parse_job", ReadOnly = false, Idempotent = false)]
    [Description(
        "Starts an asynchronous PDF parsing job for large documents. Returns immediately with a job ID. " +
        "Use get_job_status to check progress. The job runs in the background and does not block the MCP session. " +
        "This is useful for documents with hundreds of pages that would timeout in a synchronous call.")]
    public async Task<CallToolResult> StartParseJobAsync(
        [Description("Absolute path to the PDF file to parse.")] string path,
        [Description("Parse mode: 'fast', 'hybrid' or 'vlm'. Default: 'fast'.")] string mode = "fast",
        [Description("Optional page range, e.g. '5-20' or '1,3,7'. Empty = all pages.")] string? pages = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var jobId = await jobs.StartJobAsync(path, mode, pages, cancellationToken);
            var payload = new
            {
                job_id = jobId,
                status = "queued",
                message = "Job started. Use get_job_status to check progress.",
            };
            return ToolResult.Ok(payload);
        }
        catch (Exception ex)
        {
            return ToolResult.Fail(ex);
        }
    }

    [McpServerTool(Name = "get_job_status", ReadOnly = true, Idempotent = true)]
    [Description(
        "Gets the status of an asynchronous parsing job. Returns progress, status and result information. " +
        "Use the job_id returned by start_parse_job.")]
    public Task<CallToolResult> GetJobStatusAsync(
        [Description("Job ID returned by start_parse_job.")] string jobId,
        CancellationToken cancellationToken = default)
    {
        var job = jobs.GetJob(jobId);
        if (job is null)
        {
            return Task.FromResult(ToolResult.Ok(new
            {
                error = $"Job '{jobId}' not found or expired.",
            }));
        }

        var payload = new
        {
            job_id = job.Id,
            status = job.Status.ToString().ToLowerInvariant(),
            pages_processed = job.PagesProcessed,
            pages_total = job.PagesTotal,
            message = job.Message,
            created_at = job.CreatedAt,
            started_at = job.StartedAt,
            completed_at = job.CompletedAt,
            error = job.Error,
            result_path = job.ResultPath,
            result_sha1 = job.ResultSha1,
        };
        return Task.FromResult(ToolResult.Ok(payload));
    }

    [McpServerTool(Name = "list_jobs", ReadOnly = true, Idempotent = true)]
    [Description(
        "Lists all asynchronous parsing jobs, ordered by creation time (newest first). " +
        "Only jobs within the TTL window are returned.")]
    public Task<CallToolResult> ListJobsAsync(CancellationToken cancellationToken = default)
    {
        var jobsList = jobs.GetAllJobs().Select(job => new
        {
            job_id = job.Id,
            status = job.Status.ToString().ToLowerInvariant(),
            pages_processed = job.PagesProcessed,
            pages_total = job.PagesTotal,
            created_at = job.CreatedAt,
            completed_at = job.CompletedAt,
        }).ToList();

        var payload = new
        {
            jobs = jobsList,
            count = jobsList.Count,
        };
        return Task.FromResult(ToolResult.Ok(payload));
    }

    [McpServerTool(Name = "cancel_job", ReadOnly = false, Idempotent = false)]
    [Description(
        "Cancels a running or queued parsing job. The job will be marked as cancelled. " +
        "Use the job_id returned by start_parse_job.")]
    public Task<CallToolResult> CancelJobAsync(
        [Description("Job ID returned by start_parse_job.")] string jobId,
        CancellationToken cancellationToken = default)
    {
        var cancelled = jobs.CancelJob(jobId);
        var payload = new
        {
            job_id = jobId,
            cancelled,
            message = cancelled
                ? "Job cancelled successfully."
                : "Job not found or already completed.",
        };
        return Task.FromResult(ToolResult.Ok(payload));
    }
}