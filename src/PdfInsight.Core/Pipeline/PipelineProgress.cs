namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Progress report emitted while a pipeline operation runs. <see cref="Total"/> may be 0
/// when the total is unknown; <see cref="Current"/> then counts completed items only.
/// </summary>
public readonly record struct PipelineProgress(int Current, int Total, string Message);