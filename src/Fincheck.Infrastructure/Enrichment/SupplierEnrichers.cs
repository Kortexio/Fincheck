using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Enrichment;

public sealed class DemoSupplierEnricher : ISupplierEnricher
{
    public Task<SupplierEnrichment?> EnrichByNifAsync(string nif, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var digits = NormalizeDigits(nif);
        if (digits.Length != 9 || !digits.All(char.IsDigit) || !IsValidPortugueseChecksum(digits))
            return Task.FromResult<SupplierEnrichment?>(new SupplierEnrichment(digits, null, null, null, false));

        return Task.FromResult<SupplierEnrichment?>(new SupplierEnrichment(
            digits,
            $"Empresa {digits}",
            "Comércio",
            "Lisboa, Portugal",
            true));
    }

    internal static string NormalizeDigits(string nif) =>
        Regex.Replace(nif.Trim(), @"[^\d]", string.Empty);

    internal static bool IsValidPortugueseChecksum(string nineDigits)
    {
        var sum = 0;
        for (var i = 0; i < 8; i++)
            sum += (nineDigits[i] - '0') * (9 - i);

        var check = 11 - sum % 11;
        if (check >= 10)
            check = 0;

        return check == nineDigits[8] - '0';
    }
}

/// <summary>
/// HTTP enrichment against Documents:EnrichmentUrl or NifValidationUrl; falls back to DemoSupplierEnricher.
/// </summary>
public sealed class HttpSupplierEnricher : ISupplierEnricher
{
    private readonly HttpClient _http;
    private readonly DemoSupplierEnricher _fallback;
    private readonly ILogger<HttpSupplierEnricher> _logger;
    private readonly string? _endpoint;

    public HttpSupplierEnricher(
        HttpClient http,
        DemoSupplierEnricher fallback,
        IOptions<DocumentsOptions> options,
        ILogger<HttpSupplierEnricher> logger)
    {
        _http = http;
        _fallback = fallback;
        _logger = logger;
        _endpoint = FirstNonEmpty(options.Value.EnrichmentUrl, options.Value.NifValidationUrl);
        _http.Timeout = TimeSpan.FromSeconds(5);
    }

    public async Task<SupplierEnrichment?> EnrichByNifAsync(string nif, CancellationToken ct = default)
    {
        var digits = DemoSupplierEnricher.NormalizeDigits(nif);
        if (string.IsNullOrWhiteSpace(digits))
            return null;

        if (!string.IsNullOrWhiteSpace(_endpoint))
        {
            try
            {
                using var response = await _http.GetAsync(
                    $"{_endpoint.TrimEnd('/')}/{Uri.EscapeDataString(digits)}",
                    ct);
                if (response.IsSuccessStatusCode)
                {
                    var payload = await response.Content.ReadFromJsonAsync<EnrichmentResponse>(cancellationToken: ct);
                    if (payload is not null)
                    {
                        return new SupplierEnrichment(
                            digits,
                            payload.LegalName ?? payload.Name,
                            payload.Sector,
                            payload.Address,
                            payload.Valid ?? payload.IsValid ?? true);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Supplier NIF enrichment failed; falling back to demo enricher.");
            }
        }

        return await _fallback.EnrichByNifAsync(nif, ct);
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private sealed class EnrichmentResponse
    {
        [JsonPropertyName("legalName")]
        public string? LegalName { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("sector")]
        public string? Sector { get; set; }

        [JsonPropertyName("address")]
        public string? Address { get; set; }

        [JsonPropertyName("valid")]
        public bool? Valid { get; set; }

        [JsonPropertyName("isValid")]
        public bool? IsValid { get; set; }
    }
}
