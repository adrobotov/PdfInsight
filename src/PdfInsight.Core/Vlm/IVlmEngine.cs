namespace PdfInsight.Core.Vlm;

/// <summary>
/// SRV-7: a VLM backend the pipeline can drive. <see cref="VlmClient"/> talks to a
/// llama.cpp llama-server; alternative OCR backends (cloud vision, local OCR) can
/// implement the same contract and be selected through configuration.
/// </summary>
public interface IVlmEngine
{
    /// <summary>Cheap readiness probe for the backend.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends one PNG plus an instruction and returns the model's text answer.</summary>
    Task<string> ExtractAsync(byte[] png, string instruction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends one PNG plus an instruction and returns the text together with the average
    /// token logprob (when the backend can provide it).
    /// </summary>
    Task<VlmResponse> ExtractDetailedAsync(byte[] png, string instruction, CancellationToken cancellationToken = default);
}