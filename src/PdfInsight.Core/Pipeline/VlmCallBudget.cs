using System.Collections.Concurrent;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Tracks VLM call count per document and enforces budget limits.
/// Thread-safe for concurrent VLM calls.
/// </summary>
public sealed class VlmCallBudget
{
    private readonly int _maxCalls;
    private int _callCount;
    private readonly object _lock = new();

    public VlmCallBudget(int maxCalls)
    {
        _maxCalls = maxCalls;
        _callCount = 0;
    }

    /// <summary>
    /// Attempts to reserve a VLM call. Returns true if budget allows, false if exceeded.
    /// </summary>
    public bool TryReserve()
    {
        lock (_lock)
        {
            if (_maxCalls == 0) // Unlimited
            {
                _callCount++;
                return true;
            }

            if (_callCount < _maxCalls)
            {
                _callCount++;
                return true;
            }

            return false;
        }
    }

    /// <summary>Gets the current call count.</summary>
    public int CallCount
    {
        get
        {
            lock (_lock)
            {
                return _callCount;
            }
        }
    }

    /// <summary>Gets whether the budget is exhausted.</summary>
    public bool IsExhausted => _maxCalls > 0 && _callCount >= _maxCalls;
}