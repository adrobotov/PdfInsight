using PdfInsight.Core.Models;

namespace PdfInsight.Core.Pipeline;

/// <summary>Builds the parse/diff summary counters from per-page results.</summary>
internal static class ResultSummarizer
{
    public static ParseSummary BuildSummary(IReadOnlyList<ParsedPage> pages)
    {
        var ok = 0;
        var repaired = 0;
        var failed = 0;

        foreach (var page in pages)
        {
            if (page.Error is not null)
            {
                failed++;
            }
            else if (page.Engine == "vlm")
            {
                repaired++;
            }
            else
            {
                ok++;
            }
        }

        return new ParseSummary { PagesOk = ok, PagesRepaired = repaired, PagesFailed = failed };
    }

    public static DiffSummary BuildDiffSummary(IReadOnlyList<PageComparison> pages)
    {
        var compared = pages.Where(page => page.Error is null).ToList();
        var agree = compared.Count(page => page.Verdict == "agree");
        var partial = compared.Count(page => page.Verdict == "partial");
        var disagree = compared.Count(page => page.Verdict is "disagree" or "vlm_only" or "text_only");
        var failed = pages.Count - compared.Count;
        var mean = compared.Count == 0 ? 0 : Math.Round(compared.Average(page => page.Similarity), 3);

        return new DiffSummary
        {
            PagesCompared = compared.Count,
            PagesAgree = agree,
            PagesPartial = partial,
            PagesDisagree = disagree,
            PagesFailed = failed,
            MeanSimilarity = mean,
        };
    }
}
