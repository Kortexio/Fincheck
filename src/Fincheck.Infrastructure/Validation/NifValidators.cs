using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Validation;

public sealed class DemoNifValidator : INifValidator
{
    public Task<NifValidationResult> ValidateAsync(string? nif, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(nif))
            return Task.FromResult(new NifValidationResult(true));

        var digits = Regex.Replace(nif.Trim(), @"[^\d]", string.Empty);
        if (digits.Length != 9 || !digits.All(char.IsDigit))
            return Task.FromResult(new NifValidationResult(false, "NIF deve ter 9 dígitos."));

        if (!IsValidPortugueseChecksum(digits))
            return Task.FromResult(new NifValidationResult(false, "Checksum do NIF português inválido."));

        return Task.FromResult(new NifValidationResult(true));
    }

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
/// Stub for Autoridade Tributária NIF lookup; falls back to local checksum when remote fails.
/// </summary>
public sealed class HttpAtNifValidator : INifValidator
{
    private readonly HttpClient _http;
    private readonly DemoNifValidator _fallback;
    private readonly ILogger<HttpAtNifValidator> _logger;
    private readonly string? _endpoint;

    public HttpAtNifValidator(
        HttpClient http,
        DemoNifValidator fallback,
        IOptions<DocumentsOptions> options,
        ILogger<HttpAtNifValidator> logger)
    {
        _http = http;
        _fallback = fallback;
        _logger = logger;
        _endpoint = options.Value.NifValidationUrl;
        _http.Timeout = TimeSpan.FromSeconds(5);
    }

    public async Task<NifValidationResult> ValidateAsync(string? nif, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nif))
            return new NifValidationResult(true);

        if (!string.IsNullOrWhiteSpace(_endpoint))
        {
            try
            {
                using var response = await _http.GetAsync(
                    $"{_endpoint.TrimEnd('/')}/{Uri.EscapeDataString(nif.Trim())}",
                    ct);
                if (response.IsSuccessStatusCode)
                {
                    var payload = await response.Content.ReadFromJsonAsync<AtNifResponse>(cancellationToken: ct);
                    if (payload is not null)
                        return new NifValidationResult(payload.Valid, payload.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AT NIF validation failed; falling back to checksum.");
            }
        }

        return await _fallback.ValidateAsync(nif, ct);
    }

    private sealed record AtNifResponse(bool Valid, string? Message);
}
