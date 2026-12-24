using PdfInsight.Core.Pipeline;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for VLM call budget tracking (stage 10.2).
/// </summary>
public class VlmCallBudgetTests
{
    [Fact]
    public void TryReserve_UnlimitedBudget_AlwaysReturnsTrue()
    {
        var budget = new VlmCallBudget(0); // 0 = unlimited

        for (var i = 0; i < 100; i++)
        {
            Assert.True(budget.TryReserve());
        }

        Assert.Equal(100, budget.CallCount);
        Assert.False(budget.IsExhausted);
    }

    [Fact]
    public void TryReserve_LimitedBudget_RespectsLimit()
    {
        var budget = new VlmCallBudget(5);

        // First 5 calls should succeed
        for (var i = 0; i < 5; i++)
        {
            Assert.True(budget.TryReserve());
        }

        // 6th call should fail
        Assert.False(budget.TryReserve());

        Assert.Equal(5, budget.CallCount);
        Assert.True(budget.IsExhausted);
    }

    [Fact]
    public void TryReserve_ThreadSafety_CountsCorrectly()
    {
        var budget = new VlmCallBudget(10);
        var tasks = new List<Task>();
        var successCount = 0;
        var lockObj = new object();

        // Simulate concurrent calls from multiple threads
        for (var i = 0; i < 20; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                if (budget.TryReserve())
                {
                    lock (lockObj)
                    {
                        successCount++;
                    }
                }
            }));
        }

        Task.WaitAll(tasks.ToArray());

        Assert.Equal(10, successCount);
        Assert.Equal(10, budget.CallCount);
        Assert.True(budget.IsExhausted);
    }

    [Fact]
    public void IsExhausted_BeforeAnyCalls_ReturnsFalse()
    {
        var budget = new VlmCallBudget(5);

        Assert.False(budget.IsExhausted);
        Assert.Equal(0, budget.CallCount);
    }

    [Fact]
    public void IsExhausted_AfterLimitReached_ReturnsTrue()
    {
        var budget = new VlmCallBudget(3);

        budget.TryReserve();
        budget.TryReserve();
        budget.TryReserve();

        Assert.True(budget.IsExhausted);
        Assert.Equal(3, budget.CallCount);
    }
}