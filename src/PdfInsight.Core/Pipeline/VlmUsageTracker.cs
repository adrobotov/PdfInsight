using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Tracks VLM token usage and timing for a single parse operation.
/// Used to populate <see cref="ParseSummary"/> with cost information.
/// </summary>
public sealed class VlmUsageTracker
{
    private long _inputTokens;
    private long _outputTokens;
    private long _timeMs;
    private int _pagesProcessed;
    private readonly object _lock = new();

    /// <summary>Records a VLM call with token usage and timing.</summary>
    public void RecordCall(long? inputTokens, long? outputTokens, long elapsedMs)
    {
        lock (_lock)
        {
            if (inputTokens.HasValue)
            {
                _inputTokens += inputTokens.Value;
            }
            if (outputTokens.HasValue)
            {
                _outputTokens += outputTokens.Value;
            }
            _timeMs += elapsedMs;
            _pagesProcessed++;
        }
    }

    /// <summary>Creates a <see cref="ParseSummary"/> with VLM usage information.</summary>
    public ParseSummary CreateSummary(int pagesOk, int pagesRepaired, int pagesFailed)
    {
        lock (_lock)
        {
            return new ParseSummary
            {
                PagesOk = pagesOk,
                PagesRepaired = pagesRepaired,
                PagesFailed = pagesFailed,
                VlmInputTokens = _inputTokens > 0 ? _inputTokens : null,
                VlmOutputTokens = _outputTokens > 0 ? _outputTokens : null,
                VlmTimeMs = _timeMs > 0 ? _timeMs : null,
                VlmPagesProcessed = _pagesProcessed > 0 ? _pagesProcessed : null,
            };
        }
    }
}