namespace PdfInsight.Core.Vlm;

public sealed class VlmOptions
{
    /// <summary>
    /// Base URL of the llama-server instance (OpenAI-compatible API).
    /// Overridable via appsettings.json ("Vlm:BaseUrl") or the PDFINSIGHT_Vlm__BaseUrl
    /// environment variable; the appsettings value takes precedence over this default.
    /// </summary>
    public string BaseUrl { get; set; } = "http://192.168.0.22:8080";

    /// <summary>Model name passed through to llama-server; it ignores unknown names.</summary>
    public string Model { get; set; } = "qwen3-vl";

    public double Temperature { get; set; } = 0.1;
    public int MaxTokens { get; set; } = 2048;

    /// <summary>Per-request timeout; CPU inference on a full page can take minutes.</summary>
    public int TimeoutSeconds { get; set; } = 600;

    /// <summary>Master switch: when false, 'hybrid' behaves like 'fast' and no VLM calls are made.</summary>
    public bool Enabled { get; set; } = true;
}