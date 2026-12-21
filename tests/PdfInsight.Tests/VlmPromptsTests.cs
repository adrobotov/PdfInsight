using PdfInsight.Core.Vlm;

namespace PdfInsight.Tests;

/// <summary>
/// Guards the default VLM prompts: they must keep the key OCR constraints
/// (no commentary, no invented content, Markdown tables, LaTeX formulas).
/// </summary>
public class VlmPromptsTests
{
    [Fact]
    public void Page_prompt_forbids_commentary_and_invented_content()
    {
        Assert.Contains("no preamble", VlmPrompts.Page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("without inventing content", VlmPrompts.Page, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Page_prompt_requests_markdown_tables_and_latex_formulas()
    {
        Assert.Contains("| --- |", VlmPrompts.Page);
        Assert.Contains("LaTeX", VlmPrompts.Page);
        Assert.Contains("Markdown", VlmPrompts.Page);
    }

    [Fact]
    public void Page_prompt_preserves_language_and_reading_order()
    {
        Assert.Contains("Do not translate", VlmPrompts.Page);
        Assert.Contains("reading order", VlmPrompts.Page, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Region_prompt_targets_a_low_confidence_region()
    {
        Assert.Contains("low confidence", VlmPrompts.Region, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Do not invent", VlmPrompts.Region, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void System_role_is_set()
    {
        Assert.Contains("OCR engine", VlmPrompts.SystemRole);
        Assert.Contains("Never add commentary", VlmPrompts.SystemRole);
    }

    [Theory]
    [InlineData("cyrillic", "Cyrillic")]
    [InlineData("latin", "Latin")]
    [InlineData("cjk", "CJK")]
    [InlineData("arabic", "Arabic")]
    public void WithScriptHint_appends_the_detected_script(string script, string expectedName)
    {
        var result = VlmPrompts.WithScriptHint("Base instruction.", script);

        Assert.StartsWith("Base instruction.", result);
        Assert.Contains(expectedName, result);
    }

    [Fact]
    public void WithScriptHint_leaves_the_instruction_unchanged_for_unknown_script()
    {
        Assert.Equal("Base instruction.", VlmPrompts.WithScriptHint("Base instruction.", "unknown"));
        Assert.Equal("Base instruction.", VlmPrompts.WithScriptHint("Base instruction.", null));
    }
}