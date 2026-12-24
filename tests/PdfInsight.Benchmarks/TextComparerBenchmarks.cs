using BenchmarkDotNet.Attributes;
using PdfInsight.Core.Comparison;

namespace PdfInsight.Benchmarks;

/// <summary>TEST-5: token alignment between the text layer and the VLM rendering.</summary>
[MemoryDiagnoser]
public class TextComparerBenchmarks
{
    private IReadOnlyList<string> _left = [];
    private IReadOnlyList<string> _right = [];

    [GlobalSetup]
    public void Setup()
    {
        var left = Enumerable.Range(0, 800).Select(i => $"token{i % 600}").ToArray();
        var right = left.ToArray();
        right[10] = "changed";
        right[400] = "inserted";
        _left = left;
        _right = right;
    }

    [Benchmark]
    public TokenAlignment Align() => TextComparer.Align(_left, _right);
}