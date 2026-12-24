namespace PdfInsight.Core.Vlm;

/// <summary>
/// Default VLM instructions for the different extraction scenarios. Kept in one
/// place so the prompts can be tuned, versioned and tested without touching the
/// pipeline. The prompts are written for small vision models (Qwen3-VL): explicit,
/// numbered rules and a hard "output only the transcription" constraint.
/// </summary>
public static class VlmPrompts
{
    /// <summary>
    /// Bumped whenever the prompt text changes in a way that affects output, so the
    /// parse cache is invalidated and stale results are not served.
    /// </summary>
    public const string SchemaVersion = "v2";

    /// <summary>
    /// System message sent with every request: a fixed role for the model so the
    /// per-call instructions only need to describe the task.
    /// </summary>
    public const string SystemRole =
        "You are a precise OCR engine. Transcribe exactly what is visible in the image " +
        "and follow the user's formatting rules. Never add commentary or invented content.";

    /// <summary>
    /// Whole-page transcription: used by parse_pdf (hybrid repair and 'vlm' mode) and diff_engines.
    /// </summary>
    public const string Page =
        """
        You are an OCR engine. Transcribe the entire visible content of this document page as Markdown.

        Rules:
        1. Output only the transcribed content: no preamble, explanations, or comments.
        2. Preserve the reading order: top to bottom, left to right; in multi-column layouts, finish one column before the next.
        3. Keep the original language and exact wording. Do not translate, summarise, or paraphrase.
        4. Reproduce headings with Markdown levels (#, ##, ###) matching their visual hierarchy.
        5. Render tables as Markdown tables with a header row and a "| --- |" separator, keeping every column and every row.
        6. Render mathematical formulas as LaTeX: inline $...$, display $$...$$.
        7. Preserve lists (bullets and numbering) and code blocks.
        8. Transcribe text exactly as printed; if a word is illegible, give your best reading without inventing content.
        """;

    /// <summary>
    /// Region-level re-read: used by inspect_region and hybrid block repair.
    /// </summary>
    public const string Region =
        """
        You are an OCR engine. This cropped region of a page was extracted with low confidence, so re-read it from the image.

        Rules:
        1. Output only the corrected transcription of the region: no preamble or commentary.
        2. Preserve the original language, exact wording, and line structure.
        3. Render tables as Markdown tables (header row + "| --- |" separator) and formulas as LaTeX ($...$, $$...$$).
        4. Do not invent or complete text that is not visible; transcribe only what you can read.
        """;

    /// <summary>
    /// Appends a writing-system hint so small models transcribe characters of the
    /// correct script. Returns the instruction unchanged when the script is unknown.
    /// </summary>
    public static string WithScriptHint(string instruction, string? script)
    {
        if (string.IsNullOrEmpty(script) || script == "unknown")
        {
            return instruction;
        }

        var name = script switch
        {
            "cyrillic" => "Cyrillic",
            "latin" => "Latin",
            "cjk" => "CJK (Chinese/Japanese/Korean)",
            "arabic" => "Arabic",
            _ => script,
        };

        return instruction +
            $"\nThe document's text is predominantly written in the {name} script. " +
            "Transcribe its characters exactly; do not transliterate or translate.";
    }
}