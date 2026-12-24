using ModelContextProtocol;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpTools;

/// <summary>Adapts the SDK progress channel to the core pipeline progress type.</summary>
internal static class ToolProgress
{
    public static IProgress<PipelineProgress>? Adapt(IProgress<ProgressNotificationValue>? progress) =>
        progress is null
            ? null
            : new Progress<PipelineProgress>(report =>
                progress.Report(new ProgressNotificationValue
                {
                    Progress = report.Current,
                    Total = report.Total,
                    Message = report.Message,
                }));
}