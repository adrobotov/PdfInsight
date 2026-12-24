using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Wraps an <see cref="IVlmEngine"/> to track token usage and timing.
/// Used by the pipeline to populate cost information in <see cref="Models.ParseSummary"/>.
/// </summary>
internal sealed class TrackedVlmEngine : IVlmEngine
{
    private readonly IVlmEngine _inner;
    private readonly VlmUsageTracker _tracker;
    private readonly ILogger _logger;

    public TrackedVlmEngine(IVlmEngine inner, VlmUsageTracker tracker, ILogger logger)
    {
        _inner = inner;
        _tracker = tracker;
        _logger = logger;
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
        _inner.IsAvailableAsync(cancellationToken);

    public async Task<string> ExtractAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var response = await ExtractDetailedAsync(png, instruction, cancellationToken);
        return response.Text;
    }

    public async Task<VlmResponse> ExtractDetailedAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = await _inner.ExtractDetailedAsync(png, instruction, cancellationToken);
            stopwatch.Stop();

            // Record the call with token usage and timing
            _tracker.RecordCall(response.InputTokens, response.OutputTokens, stopwatch.ElapsedMilliseconds);

            return response;
        }
        catch
        {
            stopwatch.Stop();
            throw;
        }
    }
}