using System.Net.Http.Json;
using System.Text.Json;

namespace PdfInsight.Core.Vlm;

/// <summary>Raised when the local llama-server cannot serve a request.</summary>
public sealed class VlmUnavailableException(string message) : Exception(message);

/// <summary>
/// Client for a llama.cpp <c>llama-server</c> instance exposing the
/// OpenAI-compatible <c>/v1/chat/completions</c> endpoint with vision input.
/// </summary>
public sealed class VlmClient(HttpClient http, VlmOptions options)
{
    /// <summary>Cheap readiness probe against llama-server's <c>/health</c>.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("/health", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>Sends one PNG plus an instruction and returns the model's text answer.</summary>
    public async Task<string> ExtractAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            model = options.Model,
            temperature = options.Temperature,
            max_tokens = options.MaxTokens,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "image_url",
                            image_url = new { url = $"data:image/png;base64,{Convert.ToBase64String(png)}" },
                        },
                        new { type = "text", text = instruction },
                    },
                },
            },
        };

        using var response = await http.PostAsJsonAsync("/v1/chat/completions", payload, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new VlmUnavailableException(
                $"llama-server returned {(int)response.StatusCode}: {Trim(body)}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        try
        {
            return document.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;
        }
        catch (KeyNotFoundException)
        {
            throw new VlmUnavailableException(
                $"Unexpected llama-server response: {Trim(document.RootElement.GetRawText())}");
        }
    }

    private static string Trim(string value) =>
        value.Length <= 400 ? value : value[..400] + "…";
}