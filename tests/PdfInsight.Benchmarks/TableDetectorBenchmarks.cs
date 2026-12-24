using BenchmarkDotNet.Attributes;
using PdfInsight.Core.Parsing;

namespace PdfInsight.Benchmarks;

/// <summary>TEST-5: table detection over a 20×4 grid of aligned words.</summary>
[MemoryDiagnoser]
public class TableDetectorBenchmarks
{
    private WordInfo[] _words = [];
    private BlockBuildResult _build = new([], 0, 0);

    [GlobalSetup]
    public void Setup()
    {
        var words = new List<WordInfo>();
        for (var row = 0; row < 20; row++)
        {
            var y = 720 - row * 14;
            for (var column = 0; column < 4; column++)
            {
                words.Add(new WordInfo(
                    Text: $"cell{row}_{column}",
                    X: 72 + column * 130,
                    Y: y,
                    Width: 60,
                    Height: 10,
                    FontSize: 10,
                    BaselineY: y));
            }
        }

        _words = [.. words];
        _build = BlockBuilder.Build(_words, pageHeight: 792);
    }

    [Benchmark]
    public int Detect() => TableDetector.DetectTables(_words, _build).Count;
}