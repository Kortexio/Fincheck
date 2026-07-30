using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Models;
using Fincheck.Application.Options;
using Fincheck.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.ContextMemory;

public sealed class ContextMemoryClient : IContextMemoryClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly ContextMemoryOptions _options;
    private readonly ILogger<ContextMemoryClient> _logger;

    public ContextMemoryClient(
        HttpClient http,
        IOptions<ContextMemoryOptions> options,
        ILogger<ContextMemoryClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task<WikiUpsertResult> IngestDocumentAsync(
        string documentId,
        WikiUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var encodedId = Uri.EscapeDataString(documentId);
        var path = $"/apps/{Uri.EscapeDataString(_options.AppId)}/wiki/documents/{encodedId}";
        using var httpRequest = CreateRequest(HttpMethod.Put, path);
        httpRequest.Content = JsonContent.Create(request, options: JsonOptions);

        using var response = await _http.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessOrThrowAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<WikiUpsertResult>(JsonOptions, cancellationToken)
            .ConfigureAwait(false)
            ?? new WikiUpsertResult { DocumentId = documentId };
    }

    public async Task<WikiQueryResult> QueryAsync(
        WikiQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var path = $"/apps/{Uri.EscapeDataString(_options.AppId)}/wiki/query";
        using var httpRequest = CreateRequest(HttpMethod.Post, path);
        httpRequest.Content = JsonContent.Create(request, options: JsonOptions);

        using var response = await _http.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessOrThrowAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<WikiQueryResult>(JsonOptions, cancellationToken)
            .ConfigureAwait(false)
            ?? new WikiQueryResult();
    }

    public async Task UpsertInsightAsync(AiInsight insight, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            return;

        try
        {
            var tenantKey = insight.TenantId.Value.ToString("N");
            var insightKey = insight.Id.Value.ToString("N");
            var documentId = $"insights/{tenantKey}/{insightKey}";
            var sourceId = $"tenant-{tenantKey}";
            var sb = new StringBuilder();
            sb.AppendLine($"# {insight.Title}");
            sb.AppendLine();
            sb.AppendLine($"- Type: {insight.Type}");
            sb.AppendLine($"- Period: {insight.PeriodStart:yyyy-MM-dd} → {insight.PeriodEnd:yyyy-MM-dd}");
            sb.AppendLine($"- Confidence: {insight.Confidence:0.##}");
            sb.AppendLine($"- GeneratedAt: {insight.GeneratedAt:O}");
            sb.AppendLine();
            sb.AppendLine(insight.Body);
            if (!string.IsNullOrWhiteSpace(insight.FactsJson))
            {
                sb.AppendLine();
                sb.AppendLine("## Facts");
                sb.AppendLine("```json");
                sb.AppendLine(insight.FactsJson);
                sb.AppendLine("```");
            }

            await IngestDocumentAsync(
                documentId,
                new WikiUpsertRequest
                {
                    Title = insight.Title,
                    Content = sb.ToString(),
                    Summary = insight.Body.Length <= 280 ? insight.Body : insight.Body[..280] + "…",
                    SourceId = sourceId,
                    Slug = $"insight-{insightKey}",
                    Metadata = new Dictionary<string, string>
                    {
                        ["tenantId"] = tenantKey,
                        ["insightId"] = insightKey,
                        ["insightType"] = insight.Type.ToString(),
                        ["kind"] = "ai-insight"
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to upsert insight {InsightId} to ContextMemory wiki", insight.Id.Value);
        }
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException("ContextMemory is not configured (BaseUrl/ApiKey).");
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("X-App-Id", _options.AppId);
        if (!string.IsNullOrWhiteSpace(_options.UserId))
            request.Headers.TryAddWithoutValidation("X-User-Id", _options.UserId.Trim());
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey.Trim());
        return request;
    }

    private static async Task EnsureSuccessOrThrowAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new HttpRequestException(
            $"ContextMemory API returned {(int)response.StatusCode}: {body}",
            null,
            response.StatusCode);
    }
}
