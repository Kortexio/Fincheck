using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Models;
using Fincheck.Application.Options;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.AI;

/// <summary>
/// OpenAI-compatible completions for ContextMemory, vLLM, or other OpenAI-compatible hosts (<c>POST /v1/chat/completions</c>).
/// Uses ContextMemory auth headers when CM is configured; otherwise talks to <see cref="AiOptions.BaseUrl"/>.
/// </summary>
public sealed class OpenAiCompatibleLlmClient : ILlmCompletionClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly ContextMemoryOptions _cmOptions;
    private readonly AiOptions _aiOptions;
    private readonly ILogger<OpenAiCompatibleLlmClient> _logger;
    private readonly bool _viaContextMemory;

    public OpenAiCompatibleLlmClient(
        HttpClient http,
        IOptions<ContextMemoryOptions> cmOptions,
        IOptions<AiOptions> aiOptions,
        ILogger<OpenAiCompatibleLlmClient> logger)
    {
        _http = http;
        _cmOptions = cmOptions.Value;
        _aiOptions = aiOptions.Value;
        _logger = logger;
        _viaContextMemory = _cmOptions.IsConfigured;

        if (!_viaContextMemory && !string.IsNullOrWhiteSpace(_aiOptions.BaseUrl))
            _http.BaseAddress = new Uri(_aiOptions.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _aiOptions.TimeoutSeconds));
    }

    public async Task<string> CompleteAsync(string prompt, CancellationToken ct = default)
    {
        var body = new OpenAiChatCompletionRequest
        {
            Model = string.IsNullOrWhiteSpace(_aiOptions.Model) ? null : _aiOptions.Model,
            Stream = false,
            Messages =
            [
                new OpenAiChatMessageDto
                {
                    Role = "system",
                    Content = "You are Fincheck AI. Follow the user instructions exactly. Prefer Portuguese when the user writes in Portuguese."
                },
                new OpenAiChatMessageDto { Role = "user", Content = prompt }
            ]
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions");
        if (_viaContextMemory)
        {
            request.Headers.TryAddWithoutValidation("X-App-Id", _cmOptions.AppId);
            request.Headers.TryAddWithoutValidation("X-User-Id",
                string.IsNullOrWhiteSpace(_cmOptions.UserId) ? "fincheck-jobs" : _cmOptions.UserId.Trim());
            request.Headers.TryAddWithoutValidation("X-Session-Id", Guid.NewGuid().ToString("N"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cmOptions.ApiKey.Trim());
        }

        request.Content = new StringContent(
            JsonSerializer.Serialize(body, JsonOptions),
            Encoding.UTF8,
            "application/json");

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "LLM returned {Status}: {Body}",
                (int)response.StatusCode,
                raw.Length > 500 ? raw[..500] : raw);
            throw new HttpRequestException($"LLM chat returned {(int)response.StatusCode}: {raw}");
        }

        return OpenAiChatParsing.ExtractAssistantContent(raw);
    }
}
