using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Vlm;

/// <summary>
/// Structured output schema for VLM responses.
/// Supports common document extraction patterns: text, tables, forms, key-value pairs.
/// </summary>
public sealed class StructuredOutputSchema
{
    /// <summary>Schema name for identification.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "default";

    /// <summary>Schema type: text, table, form, key_value, custom.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "text";

    /// <summary>JSON Schema definition (for custom schemas).</summary>
    [JsonPropertyName("schema")]
    public JsonElement? Schema { get; set; }

    /// <summary>Field definitions for form/key_value types.</summary>
    [JsonPropertyName("fields")]
    public Dictionary<string, FieldDefinition>? Fields { get; set; }
}

/// <summary>
/// Definition of a single field in a structured schema.
/// </summary>
public sealed class FieldDefinition
{
    /// <summary>Field name/label.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>Field type: string, number, boolean, array, object.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "string";

    /// <summary>Description hint for the VLM.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>Whether this field is required.</summary>
    [JsonPropertyName("required")]
    public bool Required { get; set; }
}

/// <summary>
/// Structured VLM response containing parsed data.
/// </summary>
public sealed class StructuredVlmResponse
{
    /// <summary>Whether parsing succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    /// <summary>Extracted text content (for text type).</summary>
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    /// <summary>Extracted table data (for table type).</summary>
    [JsonPropertyName("table")]
    public List<List<string>>? Table { get; set; }

    /// <summary>Extracted form data (for form type).</summary>
    [JsonPropertyName("form")]
    public Dictionary<string, object?>? Form { get; set; }

    /// <summary>Raw JSON response from VLM.</summary>
    [JsonPropertyName("raw_json")]
    public JsonElement? RawJson { get; set; }

    /// <summary>Error message if parsing failed.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }
}

/// <summary>
/// Service for extracting structured data from VLM responses.
/// Provides schema-driven parsing of VLM output.
/// </summary>
public sealed class StructuredOutputService(
    IVlmEngine vlm,
    ILogger<StructuredOutputService> logger)
{
    /// <summary>
    /// Extracts structured data from a page image using a schema.
    /// </summary>
    public async Task<StructuredVlmResponse> ExtractStructuredAsync(
        byte[] png,
        StructuredOutputSchema schema,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Build instruction based on schema type
            var instruction = BuildInstruction(schema);

            // Call VLM
            var response = await vlm.ExtractAsync(png, instruction, cancellationToken);

            // Parse response based on schema type
            return schema.Type switch
            {
                "text" => ParseTextResponse(response),
                "table" => ParseTableResponse(response),
                "form" => ParseFormResponse(response, schema),
                "key_value" => ParseKeyValueResponse(response, schema),
                _ => ParseCustomResponse(response, schema)
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Structured extraction failed");
            return new StructuredVlmResponse
            {
                Success = false,
                Error = ex.Message
            };
        }
    }

    private static string BuildInstruction(StructuredOutputSchema schema)
    {
        return schema.Type switch
        {
            "text" => "Extract all text from this document page. Return as plain text.",
            "table" => "Extract all tables from this document page. Return as JSON array of arrays (rows of cells).",
            "form" => $"Extract the following fields from this form: {GetFieldNames(schema.Fields)}. Return as JSON object.",
            "key_value" => $"Extract key-value pairs from this document. Return as JSON object.",
            _ => "Extract data from this document page."
        };
    }

    private static string GetFieldNames(Dictionary<string, FieldDefinition>? fields)
    {
        if (fields is null || fields.Count == 0)
        {
            return "none specified";
        }

        return string.Join(", ", fields.Keys);
    }

    private StructuredVlmResponse ParseTextResponse(string response)
    {
        return new StructuredVlmResponse
        {
            Success = true,
            Text = response
        };
    }

    private StructuredVlmResponse ParseTableResponse(string response)
    {
        try
        {
            // Try to parse as JSON array of arrays
            var table = JsonSerializer.Deserialize<List<List<string>>>(response);
            return new StructuredVlmResponse
            {
                Success = true,
                Table = table
            };
        }
        catch
        {
            // If parsing fails, return raw text
            logger.LogWarning("Failed to parse table response as JSON");
            return new StructuredVlmResponse
            {
                Success = true,
                Text = response
            };
        }
    }

    private StructuredVlmResponse ParseFormResponse(string response, StructuredOutputSchema schema)
    {
        try
        {
            var form = JsonSerializer.Deserialize<Dictionary<string, object?>>(response);
            return new StructuredVlmResponse
            {
                Success = true,
                Form = form
            };
        }
        catch
        {
            logger.LogWarning("Failed to parse form response as JSON");
            return new StructuredVlmResponse
            {
                Success = true,
                Text = response
            };
        }
    }

    private StructuredVlmResponse ParseKeyValueResponse(string response, StructuredOutputSchema schema)
    {
        return ParseFormResponse(response, schema);
    }

    private StructuredVlmResponse ParseCustomResponse(string response, StructuredOutputSchema schema)
    {
        try
        {
            var json = JsonSerializer.Deserialize<JsonElement>(response);
            return new StructuredVlmResponse
            {
                Success = true,
                RawJson = json
            };
        }
        catch
        {
            logger.LogWarning("Failed to parse custom response as JSON");
            return new StructuredVlmResponse
            {
                Success = true,
                Text = response
            };
        }
    }
}