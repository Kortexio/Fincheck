using System.Text;
using System.Text.Json;
using Fincheck.Application.Models;

namespace Fincheck.Infrastructure.AI;

internal static class OpenAiChatParsing
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    public static string ExtractAssistantContent(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            // OpenAI-compatible
            if (root.TryGetProperty("choices", out var choices)
                && choices.ValueKind == JsonValueKind.Array
                && choices.GetArrayLength() > 0)
            {
                var choice = choices[0];
                if (choice.TryGetProperty("message", out var message)
                    && message.TryGetProperty("content", out var content))
                    return ExtractContentElement(content);
                if (choice.TryGetProperty("delta", out var delta)
                    && delta.TryGetProperty("content", out var deltaContent))
                    return ExtractContentElement(deltaContent);
            }

            // Legacy non-OpenAI envelope
            if (root.TryGetProperty("message", out var nativeMessage)
                && nativeMessage.TryGetProperty("content", out var nativeContent))
                return nativeContent.GetString() ?? string.Empty;
            if (root.TryGetProperty("response", out var response))
                return response.GetString() ?? string.Empty;
        }
        catch (JsonException)
        {
            var sb = new StringBuilder();
            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var payload = line;
                if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    payload = line["data:".Length..].Trim();
                    if (payload is "[DONE]")
                        break;
                }

                try
                {
                    var chunk = JsonSerializer.Deserialize<OpenAiChatCompletionResponse>(payload, JsonOptions);
                    var part = chunk?.Choices?.FirstOrDefault()?.Delta?.Content
                        ?? chunk?.Choices?.FirstOrDefault()?.Message?.Content;
                    if (!string.IsNullOrEmpty(part))
                        sb.Append(part);
                }
                catch (JsonException)
                {
                    try
                    {
                        var legacy = JsonSerializer.Deserialize<LegacyNativeChatResponse>(payload, JsonOptions);
                        if (!string.IsNullOrEmpty(legacy?.Message?.Content))
                            sb.Append(legacy.Message.Content);
                        else if (!string.IsNullOrEmpty(legacy?.Response))
                            sb.Append(legacy.Response);
                    }
                    catch (JsonException)
                    {
                    }
                }
            }

            if (sb.Length > 0)
                return sb.ToString();
        }

        return string.Empty;
    }

    private static string ExtractContentElement(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String)
            return content.GetString() ?? string.Empty;
        if (content.ValueKind == JsonValueKind.Null || content.ValueKind == JsonValueKind.Undefined)
            return string.Empty;
        return content.ToString();
    }
}
