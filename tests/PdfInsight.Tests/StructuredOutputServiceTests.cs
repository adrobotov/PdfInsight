using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PdfInsight.Core.Vlm;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for structured output service (stage 12.2).
/// </summary>
public class StructuredOutputServiceTests
{
    private readonly ILogger<StructuredOutputService> _logger =
        NullLogger<StructuredOutputService>.Instance;

    [Fact]
    public void StructuredOutputSchema_DefaultValues()
    {
        var schema = new StructuredOutputSchema();

        Assert.Equal("default", schema.Name);
        Assert.Equal("text", schema.Type);
        Assert.Null(schema.Schema);
        Assert.Null(schema.Fields);
    }

    [Fact]
    public void FieldDefinition_DefaultValues()
    {
        var field = new FieldDefinition();

        Assert.Equal("", field.Name);
        Assert.Equal("string", field.Type);
        Assert.Null(field.Description);
        Assert.False(field.Required);
    }

    [Fact]
    public void StructuredVlmResponse_DefaultValues()
    {
        var response = new StructuredVlmResponse();

        Assert.False(response.Success);
        Assert.Null(response.Text);
        Assert.Null(response.Table);
        Assert.Null(response.Form);
        Assert.Null(response.RawJson);
        Assert.Null(response.Error);
    }

    [Fact]
    public async Task StructuredOutputService_TextSchema_ReturnsText()
    {
        var mockEngine = new MockVlmEngine("This is extracted text");
        var service = new StructuredOutputService(mockEngine, _logger);
        var schema = new StructuredOutputSchema { Type = "text" };

        var result = await service.ExtractStructuredAsync(Array.Empty<byte>(), schema);

        Assert.True(result.Success);
        Assert.Equal("This is extracted text", result.Text);
    }

    [Fact]
    public async Task StructuredOutputService_TableSchema_ValidJson_ParsesTable()
    {
        var jsonResponse = "[[\"cell1\", \"cell2\"], [\"cell3\", \"cell4\"]]";
        var mockEngine = new MockVlmEngine(jsonResponse);
        var service = new StructuredOutputService(mockEngine, _logger);
        var schema = new StructuredOutputSchema { Type = "table" };

        var result = await service.ExtractStructuredAsync(Array.Empty<byte>(), schema);

        Assert.True(result.Success);
        Assert.NotNull(result.Table);
        Assert.Equal(2, result.Table!.Count);
        Assert.Equal(2, result.Table[0].Count);
    }

    [Fact]
    public async Task StructuredOutputService_FormSchema_ValidJson_ParsesForm()
    {
        var jsonResponse = """{"name": "John", "age": 30}""";
        var mockEngine = new MockVlmEngine(jsonResponse);
        var service = new StructuredOutputService(mockEngine, _logger);
        var schema = new StructuredOutputSchema
        {
            Type = "form",
            Fields = new Dictionary<string, FieldDefinition>
            {
                ["name"] = new FieldDefinition { Name = "name", Type = "string" },
                ["age"] = new FieldDefinition { Name = "age", Type = "number" }
            }
        };

        var result = await service.ExtractStructuredAsync(Array.Empty<byte>(), schema);

        Assert.True(result.Success);
        Assert.NotNull(result.Form);
        Assert.Equal(2, result.Form!.Count);
    }

    private class MockVlmEngine : IVlmEngine
    {
        private readonly string _response;

        public MockVlmEngine(string response)
        {
            _response = response;
        }

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(true);
        }

        public Task<string> ExtractAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_response);
        }

        public Task<VlmResponse> ExtractDetailedAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new VlmResponse(_response, null));
        }
    }
}