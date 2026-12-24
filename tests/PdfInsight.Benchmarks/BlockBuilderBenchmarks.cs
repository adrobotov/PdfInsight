using BenchmarkDotNet.Attributes;
using PdfInsight.Core.Parsing;

namespace PdfInsight.Benchmarks;

/// <summary>
/// TEST-5: block building is on the hot path of every page; the benchmark feeds a
/// dense A4 page (about 600 words) to catch quadratic regressions.
/// </summary>
[MemoryDiagnoser]
public class BlockBuilderBenchmarks
{
    private WordInfo[] _words = [];

    [GlobalSetup]
    public void Setup()
    {
        var words = new List<WordInfo>();
        const double left = 72;
        const double top = 760;
        const double lineHeight = 12;
        const double wordWidth = 40;
        const double wordGap = 5;

        for (var line = 0; line < 50; line++)
        {
            var y = top - line * lineHeight;
            for (var word = 0; word < 12; word++)
            {
                words.Add(new WordInfo(
                    Text: $"word{line}_{word}",
                    X: left + word * (wordWidth + wordGap),
                    Y: y,
                    Width: wordWidth,
                    Height: 10,
                    FontSize: 10,
                    BaselineY: y));
            }
        }

        _words = [.. words];
    }

    [Benchmark]
    public int Build() => BlockBuilder.Build(_words, pageHeight: 792).Blocks.Count;
}