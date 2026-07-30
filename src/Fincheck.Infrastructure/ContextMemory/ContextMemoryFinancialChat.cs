using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Models;
using Fincheck.Application.Options;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.AI;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.ContextMemory;

/// <summary>Financial chat via ContextMemory POST /api/chat (session memory + wiki tools).</summary>
public sealed class ContextMemoryFinancialChat : IFinancialChat
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly ContextMemoryOptions _options;
    private readonly AiOptions _aiOptions;
    private readonly IContextMemoryClient _wiki;
    private readonly DemoFinancialChat _fallback;
    private readonly ILogger<ContextMemoryFinancialChat> _logger;

    public ContextMemoryFinancialChat(
        HttpClient http,
        IOptions<ContextMemoryOptions> options,
        IOptions<AiOptions> aiOptions,
        IContextMemoryClient wiki,
        DemoFinancialChat fallback,
        ILogger<ContextMemoryFinancialChat> logger)
    {
        _http = http;
        _options = options.Value;
        _aiOptions = aiOptions.Value;
        _wiki = wiki;
        _fallback = fallback;
        _logger = logger;
    }

    public async Task<FinancialChatReply> AskAsync(
        TenantId tenantId,
        string question,
        string? sessionId = null,
        string? userId = null,
        CancellationToken ct = default)
    {
        if (!_options.IsConfigured)
            return await _fallback.AskAsync(tenantId, question, sessionId, userId, ct).ConfigureAwait(false);

        try
        {
            var effectiveSession = string.IsNullOrWhiteSpace(sessionId)
                ? Guid.NewGuid().ToString("N")
                : sessionId.Trim();
            var effectiveUser = ResolveUserId(tenantId, userId);
            var tenantKey = tenantId.Value.ToString("N");
            var sourceId = $"tenant-{tenantKey}";

            var wikiSnippets = string.Empty;
            try
            {
                var wiki = await _wiki.QueryAsync(
                    new WikiQueryRequest
                    {
                        Query = question,
                        SourceId = sourceId,
                        TopK = 6,
                        BudgetChars = 8000
                    },
                    ct).ConfigureAwait(false);
                wikiSnippets = wiki.CompiledMarkdown?.Trim() ?? string.Empty;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "ContextMemory wiki query skipped for tenant {TenantId}", tenantId.Value);
            }

            var system = new StringBuilder()
                .AppendLine("You are Fincheck, a concise financial assistant for a Portuguese SME.")
                .AppendLine("Answer in Portuguese. Prefer tenant wiki memory and the conversation session.")
                .AppendLine($"TenantId: {tenantKey}");
            if (!string.IsNullOrWhiteSpace(wikiSnippets))
            {
                system.AppendLine("Relevant tenant memory (insights and prior knowledge):");
                system.AppendLine(wikiSnippets);
            }

            var body = new OllamaChatRequest
            {
                Model = string.IsNullOrWhiteSpace(_aiOptions.Model) ? null : _aiOptions.Model,
                Stream = false,
                Think = false,
                Options = new OllamaChatOptions
                {
                    NumCtx = _options.NumCtx > 0 ? _options.NumCtx : 32768
                },
                Messages =
                [
                    new OllamaChatMessage { Role = "system", Content = system.ToString() },
                    new OllamaChatMessage { Role = "user", Content = question }
                ]
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat");
            request.Headers.TryAddWithoutValidation("X-App-Id", _options.AppId);
            request.Headers.TryAddWithoutValidation("X-User-Id", effectiveUser);
            request.Headers.TryAddWithoutValidation("X-Session-Id", effectiveSession);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey.Trim());
            request.Content = new StringContent(
                JsonSerializer.Serialize(body, JsonOptions),
                Encoding.UTF8,
                "application/json");

            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            var raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"ContextMemory chat returned {(int)response.StatusCode}: {raw}");

            var resolvedSession = effectiveSession;
            if (response.Headers.TryGetValues("X-Session-Id", out var sessionValues))
            {
                var fromHeader = sessionValues.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(fromHeader))
                    resolvedSession = fromHeader.Trim();
            }

            var answer = ParseChatAnswer(raw);
            if (string.IsNullOrWhiteSpace(answer))
                return await _fallback.AskAsync(tenantId, question, resolvedSession, userId, ct).ConfigureAwait(false);

            return new FinancialChatReply { Answer = answer.Trim(), SessionId = resolvedSession };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ContextMemory financial chat failed; using demo router.");
            return await _fallback.AskAsync(tenantId, question, sessionId, userId, ct).ConfigureAwait(false);
        }
    }

    private string ResolveUserId(TenantId tenantId, string? userId)
    {
        if (!string.IsNullOrWhiteSpace(userId))
            return $"{tenantId.Value:N}:{userId.Trim()}";
        if (!string.IsNullOrWhiteSpace(_options.UserId))
            return $"{tenantId.Value:N}:{_options.UserId.Trim()}";
        return $"tenant-{tenantId.Value:N}";
    }

    private static string ParseChatAnswer(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.TryGetProperty("message", out var message) &&
                message.TryGetProperty("content", out var content))
                return content.GetString() ?? string.Empty;
            if (root.TryGetProperty("response", out var response))
                return response.GetString() ?? string.Empty;
        }
        catch (JsonException)
        {
            // NDJSON stream fallback: concatenate message.content chunks
            var sb = new StringBuilder();
            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line, JsonOptions);
                    if (!string.IsNullOrEmpty(chunk?.Message?.Content))
                        sb.Append(chunk.Message.Content);
                    else if (!string.IsNullOrEmpty(chunk?.Response))
                        sb.Append(chunk.Response);
                }
                catch (JsonException)
                {
                    // ignore malformed lines
                }
            }
            if (sb.Length > 0)
                return sb.ToString();
        }

            return string.Empty;
    }
}
