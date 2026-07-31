using System.Text.Json;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.AI;

public sealed class PassthroughInsightNarrator : IInsightNarrator
{
    public Task<InsightNarrative?> NarrateAsync(
        AiInsightType type,
        string factsJson,
        string fallbackTitle,
        string fallbackBody,
        CancellationToken ct = default) =>
        Task.FromResult<InsightNarrative?>(new InsightNarrative(fallbackTitle, fallbackBody));
}

public sealed class OllamaInsightNarrator : IInsightNarrator
{
    private readonly ILlmCompletionClient _llm;
    private readonly ILogger<OllamaInsightNarrator> _logger;

    public OllamaInsightNarrator(
        ILlmCompletionClient llm,
        ILogger<OllamaInsightNarrator> logger)
    {
        _llm = llm;
        _logger = logger;
    }

    public async Task<InsightNarrative?> NarrateAsync(
        AiInsightType type,
        string factsJson,
        string fallbackTitle,
        string fallbackBody,
        CancellationToken ct = default)
    {
        try
        {
            var prompt =
                $"És um assistente financeiro para PME em Portugal. Tipo de insight: {type}. " +
                "Com base APENAS nestes factos JSON, escreve título e corpo em português. " +
                "NÃO inventes números. Responde APENAS JSON: {\"title\":\"...\",\"body\":\"...\"}.\n\n" +
                factsJson;

            var raw = await _llm.CompleteAsync(prompt, ct);

            var start = raw.IndexOf('{');
            var end = raw.LastIndexOf('}');
            if (start < 0 || end <= start)
                return new InsightNarrative(fallbackTitle, fallbackBody);

            using var parsed = JsonDocument.Parse(raw[start..(end + 1)]);
            var title = parsed.RootElement.TryGetProperty("title", out var t) ? t.GetString() : null;
            var body = parsed.RootElement.TryGetProperty("body", out var b) ? b.GetString() : null;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
                return new InsightNarrative(fallbackTitle, fallbackBody);

            return new InsightNarrative(title.Trim(), body.Trim(), 78m);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Insight narration failed for {Type}; using fallback text.", type);
            return new InsightNarrative(fallbackTitle, fallbackBody);
        }
    }
}
