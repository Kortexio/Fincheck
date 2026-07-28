using System.Net.Http.Json;
using System.Text.Json;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.Enums;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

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
    private readonly HttpClient _http;
    private readonly AiOptions _options;
    private readonly ILogger<OllamaInsightNarrator> _logger;

    public OllamaInsightNarrator(
        HttpClient http,
        IOptions<AiOptions> options,
        ILogger<OllamaInsightNarrator> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds));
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

            var payload = new { model = _options.Model, prompt, stream = false, format = "json" };
            using var response = await _http.PostAsJsonAsync("api/generate", payload, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var raw = doc.RootElement.TryGetProperty("response", out var r)
                ? r.GetString() ?? string.Empty
                : string.Empty;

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
