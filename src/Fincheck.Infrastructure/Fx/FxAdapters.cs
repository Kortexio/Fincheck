using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.Enums;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Fx;

public sealed class DemoFxRateProvider : IFxRateProvider
{
    /// <summary>Fixed demo rate: 1 EUR = 5.4 BRL → BRL→EUR = 1/5.4.</summary>
    public const decimal EurToBrl = 5.4m;

    public Task<decimal> GetRateAsync(Currency from, Currency to, DateOnly date, CancellationToken ct = default)
    {
        if (from == to)
            return Task.FromResult(1m);

        if (from == Currency.EUR && to == Currency.BRL)
            return Task.FromResult(EurToBrl);

        if (from == Currency.BRL && to == Currency.EUR)
            return Task.FromResult(1m / EurToBrl);

        throw new NotSupportedException($"FX pair {from}/{to} is not supported.");
    }
}

/// <summary>
/// Optional ECB HTTP stub — falls back to <see cref="DemoFxRateProvider"/> on any failure.
/// </summary>
public sealed class EcbHttpFxRateProvider : IFxRateProvider
{
    private readonly HttpClient _http;
    private readonly DemoFxRateProvider _fallback;
    private readonly ILogger<EcbHttpFxRateProvider> _logger;

    public EcbHttpFxRateProvider(
        HttpClient http,
        DemoFxRateProvider fallback,
        ILogger<EcbHttpFxRateProvider> logger)
    {
        _http = http;
        _fallback = fallback;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(8);
    }

    public async Task<decimal> GetRateAsync(Currency from, Currency to, DateOnly date, CancellationToken ct = default)
    {
        if (from == to)
            return 1m;

        try
        {
            // Frankfurter (ECB-backed) public API stub.
            var url =
                $"https://api.frankfurter.app/{date:yyyy-MM-dd}?from={from}&to={to}";
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                return await _fallback.GetRateAsync(from, to, date, ct);

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await System.Text.Json.JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (doc.RootElement.TryGetProperty("rates", out var rates)
                && rates.TryGetProperty(to.ToString(), out var rateEl)
                && rateEl.TryGetDecimal(out var rate)
                && rate > 0)
            {
                return rate;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ECB FX fetch failed for {From}/{To}; using demo rate.", from, to);
        }

        return await _fallback.GetRateAsync(from, to, date, ct);
    }
}

public sealed class ConfiguredIngestionMailbox : IIngestionMailbox
{
    private readonly EmailOptions _options;

    public ConfiguredIngestionMailbox(IOptions<EmailOptions> options) => _options = options.Value;

    public string? FormatAddress(string schemaName)
    {
        var domain = _options.DedicatedInboxDomain?.Trim();
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(schemaName))
            return null;

        return $"invoices+{schemaName.Trim().ToLowerInvariant()}@{domain}";
    }
}
