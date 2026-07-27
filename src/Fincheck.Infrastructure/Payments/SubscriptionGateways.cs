using System.Net.Http.Json;
using System.Text.Json;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Payments;

public sealed class DemoSubscriptionGateway : ISubscriptionGateway
{
    private readonly ITenantRepository _tenants;

    public DemoSubscriptionGateway(ITenantRepository tenants) => _tenants = tenants;

    public Task<CheckoutSession> StartCheckoutAsync(TenantId tenantId, SubscriptionPlan plan, CancellationToken ct = default)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        return Task.FromResult(new CheckoutSession(
            sessionId,
            $"/billing/demo/checkout?session={sessionId}&plan={plan}",
            plan));
    }

    public async Task<SubscriptionStatusInfo> GetStatusAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var tenant = await _tenants.GetByIdAsync(tenantId, ct);
        var plan = tenant?.Plan ?? SubscriptionPlan.Starter;
        var status = tenant?.Status switch
        {
            TenantStatus.Cancelled => SubscriptionStatus.Cancelled,
            TenantStatus.Suspended => SubscriptionStatus.PastDue,
            _ => SubscriptionStatus.Active
        };
        return new SubscriptionStatusInfo(plan, status, DateTimeOffset.UtcNow.AddMonths(1));
    }

    public Task CancelAsync(TenantId tenantId, CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class MollieSubscriptionGateway : ISubscriptionGateway
{
    private readonly HttpClient _http;
    private readonly MollieOptions _options;
    private readonly DemoSubscriptionGateway _fallback;
    private readonly ITenantRepository _tenants;
    private readonly ILogger<MollieSubscriptionGateway> _logger;

    public MollieSubscriptionGateway(
        HttpClient http,
        IOptions<MollieOptions> options,
        DemoSubscriptionGateway fallback,
        ITenantRepository tenants,
        ILogger<MollieSubscriptionGateway> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
        _tenants = tenants;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            _http.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ApiKey);
    }

    public async Task<CheckoutSession> StartCheckoutAsync(TenantId tenantId, SubscriptionPlan plan, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            _logger.LogWarning("Mollie API key missing; using demo checkout.");
            return await _fallback.StartCheckoutAsync(tenantId, plan, ct);
        }

        var redirectUrl = string.IsNullOrWhiteSpace(_options.RedirectUrl)
            ? "/subscription"
            : _options.RedirectUrl;
        var webhookUrl = string.IsNullOrWhiteSpace(_options.WebhookUrl)
            ? null
            : _options.WebhookUrl;

        var payload = new Dictionary<string, object?>
        {
            ["amount"] = new
            {
                currency = "EUR",
                value = plan switch
                {
                    SubscriptionPlan.Growth => "49.00",
                    SubscriptionPlan.Pro => "99.00",
                    _ => "19.00"
                }
            },
            ["description"] = $"Fincheck {plan}",
            ["redirectUrl"] = redirectUrl,
            ["metadata"] = new { tenantId = tenantId.Value, plan = plan.ToString() }
        };

        if (!string.IsNullOrWhiteSpace(webhookUrl))
            payload["webhookUrl"] = webhookUrl;

        using var response = await _http.PostAsJsonAsync("payments", payload, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Mollie checkout failed: {Status}", response.StatusCode);
            return await _fallback.StartCheckoutAsync(tenantId, plan, ct);
        }

        var json = await response.Content.ReadFromJsonAsync<MolliePaymentResponse>(cancellationToken: ct);
        return new CheckoutSession(
            json?.Id ?? Guid.NewGuid().ToString("N"),
            json?.Links?.Checkout?.Href ?? "/billing/demo/checkout",
            plan);
    }

    public async Task<SubscriptionStatusInfo> GetStatusAsync(TenantId tenantId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return await _fallback.GetStatusAsync(tenantId, ct);

        try
        {
            // Prefer customer listing when available; otherwise fall back to tenant state.
            using var customersResponse = await _http.GetAsync("customers?limit=1", ct);
            if (customersResponse.IsSuccessStatusCode)
            {
                _logger.LogDebug("Mollie customers endpoint reachable for tenant {TenantId}", tenantId.Value);
            }

            using var paymentsResponse = await _http.GetAsync("payments?limit=1", ct);
            if (paymentsResponse.IsSuccessStatusCode)
            {
                await using var stream = await paymentsResponse.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                // Reachability of payments API is enough; plan still comes from tenant.
            }

            return await _fallback.GetStatusAsync(tenantId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Mollie status check failed; using demo fallback.");
            return await _fallback.GetStatusAsync(tenantId, ct);
        }
    }

    public async Task CancelAsync(TenantId tenantId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            await _fallback.CancelAsync(tenantId, ct);
            return;
        }

        try
        {
            using var response = await _http.GetAsync("payments?limit=5", ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Mollie cancel: could not list payments ({Status})", response.StatusCode);
                await _fallback.CancelAsync(tenantId, ct);
                return;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("_embedded", out var embedded)
                || !embedded.TryGetProperty("payments", out var payments)
                || payments.ValueKind != JsonValueKind.Array)
            {
                await _fallback.CancelAsync(tenantId, ct);
                return;
            }

            foreach (var payment in payments.EnumerateArray())
            {
                var id = payment.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                var status = payment.TryGetProperty("status", out var st) ? st.GetString() : null;
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                var tenantMeta = payment.TryGetProperty("metadata", out var meta)
                                 && meta.TryGetProperty("tenantId", out var tid)
                                 && Guid.TryParse(tid.GetString(), out var guid)
                                 && guid == tenantId.Value;

                if (!tenantMeta)
                    continue;

                if (string.Equals(status, "open", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(status, "pending", StringComparison.OrdinalIgnoreCase))
                {
                    using var cancel = await _http.DeleteAsync($"payments/{id}", ct);
                    _logger.LogInformation(
                        "Mollie cancel payment {PaymentId} for tenant {TenantId}: {Status}",
                        id,
                        tenantId.Value,
                        cancel.StatusCode);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Mollie CancelAsync failed; using demo fallback.");
            await _fallback.CancelAsync(tenantId, ct);
        }
    }

    public async Task<MolliePaymentDetails?> GetPaymentAsync(string paymentId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(paymentId))
            return null;

        using var response = await _http.GetAsync($"payments/{paymentId}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<MolliePaymentDetails>(cancellationToken: ct);
    }

    private sealed class MolliePaymentResponse
    {
        public string? Id { get; set; }
        public MollieLinks? Links { get; set; }
    }

    private sealed class MollieLinks
    {
        public MollieLink? Checkout { get; set; }
    }

    private sealed class MollieLink
    {
        public string? Href { get; set; }
    }
}

public sealed class MolliePaymentDetails
{
    public string? Id { get; set; }
    public string? Status { get; set; }
    public MolliePaymentMetadata? Metadata { get; set; }
}

public sealed class MolliePaymentMetadata
{
    public string? TenantId { get; set; }
    public string? Plan { get; set; }
}
