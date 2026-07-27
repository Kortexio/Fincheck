using System.Net.Http.Json;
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
        return new SubscriptionStatusInfo(plan, SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddMonths(1));
    }

    public Task CancelAsync(TenantId tenantId, CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class MollieSubscriptionGateway : ISubscriptionGateway
{
    private readonly HttpClient _http;
    private readonly MollieOptions _options;
    private readonly DemoSubscriptionGateway _fallback;
    private readonly ILogger<MollieSubscriptionGateway> _logger;

    public MollieSubscriptionGateway(
        HttpClient http,
        IOptions<MollieOptions> options,
        DemoSubscriptionGateway fallback,
        ILogger<MollieSubscriptionGateway> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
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

        var payload = new
        {
            amount = new { currency = "EUR", value = plan switch
            {
                SubscriptionPlan.Growth => "49.00",
                SubscriptionPlan.Pro => "99.00",
                _ => "19.00"
            }},
            description = $"Fincheck {plan}",
            redirectUrl = _options.WebhookUrl,
            webhookUrl = _options.WebhookUrl,
            metadata = new { tenantId = tenantId.Value, plan = plan.ToString() }
        };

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

    public Task<SubscriptionStatusInfo> GetStatusAsync(TenantId tenantId, CancellationToken ct = default) =>
        _fallback.GetStatusAsync(tenantId, ct);

    public Task CancelAsync(TenantId tenantId, CancellationToken ct = default) =>
        _fallback.CancelAsync(tenantId, ct);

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
