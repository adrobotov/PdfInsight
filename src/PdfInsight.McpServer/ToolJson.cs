using System.Text.Json;
using System.Text.Json.Serialization;

namespace PdfInsight.McpServer;

/// <summary>JSON contract for MCP tool responses: snake_case, enums as strings, nulls omitted.</summary>
internal static class ToolJson
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };
}