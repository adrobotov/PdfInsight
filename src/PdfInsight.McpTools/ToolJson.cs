using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PdfInsight.McpTools;

/// <summary>
/// JSON contract for MCP tool responses and tool parameters: snake_case, enums as
/// strings, nulls omitted. Passing <see cref="Default"/> to <c>WithToolsFromAssembly</c>
/// makes multi-word tool arguments such as <c>includeBlocks</c> arrive as
/// <c>include_blocks</c>, matching the response contract.
/// </summary>
public static class ToolJson
{
    /// <summary>Options for serializing tool responses.</summary>
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    /// <summary>
    /// Options for tool parameter marshalling. The web defaults provide the type
    /// info resolver the MCP tool factory requires before marking the options read-only.
    /// </summary>
    public static readonly JsonSerializerOptions ParameterOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };
}
