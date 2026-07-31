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

/// <summary>Financial chat via OpenAI-compatible <c>/v1/chat/completions</c> (CM session memory + wiki).</summary>
public sealed class ContextMemoryFinancialChat : IFinancialChat
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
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

            var body = new OpenAiChatCompletionRequest
            {
                Model = string.IsNullOrWhiteSpace(_aiOptions.Model) ? null : _aiOptions.Model,
                Stream = false,
                Messages =
                [
                    new OpenAiChatMessageDto { Role = "system", Content = system.ToString() },
                    new OpenAiChatMessageDto { Role = "user", Content = question }
                ]
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions");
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
                throw new HttpRequestException($"LLM chat returned {(int)response.StatusCode}: {raw}");

            var resolvedSession = effectiveSession;
            if (response.Headers.TryGetValues("X-Session-Id", out var sessionValues))
            {
                var fromHeader = sessionValues.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(fromHeader))
                    resolvedSession = fromHeader.Trim();
            }

            var answer = OpenAiChatParsing.ExtractAssistantContent(raw);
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
}
