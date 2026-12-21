using PdfInsight.Core.Vlm;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for <see cref="VlmConcurrencyLimiter"/>: it must bound concurrent
/// acquisitions to the configured maximum and release them correctly.
/// </summary>
public class VlmConcurrencyLimiterTests
{
    [Fact]
    public async Task Limiter_bounds_concurrent_acquisitions()
    {
        using var limiter = new VlmConcurrencyLimiter(2);
        var current = 0;
        var peak = 0;

        await Parallel.ForEachAsync(Enumerable.Range(0, 8), async (_, token) =>
        {
            await limiter.AcquireAsync(token);
            try
            {
                var now = Interlocked.Increment(ref current);
                InterlockedMax(ref peak, now);
                await Task.Delay(20, token);
                Interlocked.Decrement(ref current);
            }
            finally
            {
                limiter.Release();
            }
        });

        Assert.Equal(2, peak);
    }

    [Fact]
    public async Task Limiter_releases_after_exception()
    {
        using var limiter = new VlmConcurrencyLimiter(1);

        await limiter.AcquireAsync();
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException)
        {
            // Expected.
        }
        finally
        {
            limiter.Release();
        }

        // Must be able to acquire again — the slot was released in finally.
        await limiter.AcquireAsync();
        limiter.Release();
    }

    [Fact]
    public async Task Limiter_respects_cancellation()
    {
        using var limiter = new VlmConcurrencyLimiter(1);
        await limiter.AcquireAsync();

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => limiter.AcquireAsync(cts.Token));

        limiter.Release();
    }

    [Fact]
    public void Limiter_rejects_non_positive_concurrency()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new VlmConcurrencyLimiter(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VlmConcurrencyLimiter(-1));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        do
        {
            current = target;
            if (value <= current)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref target, value, current) != current);
    }
}