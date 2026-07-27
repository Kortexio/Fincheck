using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Push;

public sealed class DemoPushNotifier : IPushNotifier
{
    private readonly IPushSubscriptionRepository _subscriptions;
    private readonly ILogger<DemoPushNotifier> _logger;

    public DemoPushNotifier(
        IPushSubscriptionRepository subscriptions,
        ILogger<DemoPushNotifier> logger)
    {
        _subscriptions = subscriptions;
        _logger = logger;
    }

    public async Task SendAsync(TenantId tenantId, string title, string body, CancellationToken ct = default)
    {
        var subscriptions = await _subscriptions.ListByTenantAsync(tenantId, ct);
        _logger.LogInformation(
            "Demo push to tenant {TenantId}: \"{Title}\" — {Body} ({Count} subscription(s))",
            tenantId.Value,
            title,
            body,
            subscriptions.Count);

        foreach (var sub in subscriptions)
        {
            _logger.LogInformation(
                "Demo push → endpoint={Endpoint} user={User}",
                sub.Endpoint,
                sub.UserExternalId);
        }
    }
}

/// <summary>
/// Placeholder for a real Web Push sender. Without a WebPush library it logs like demo
/// and documents the payload that would be sent. Wire when Push:UseDemo=false.
/// </summary>
public sealed class WebPushNotifier : IPushNotifier
{
    private readonly IPushSubscriptionRepository _subscriptions;
    private readonly PushOptions _options;
    private readonly ILogger<WebPushNotifier> _logger;

    public WebPushNotifier(
        IPushSubscriptionRepository subscriptions,
        IOptions<PushOptions> options,
        ILogger<WebPushNotifier> logger)
    {
        _subscriptions = subscriptions;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(TenantId tenantId, string title, string body, CancellationToken ct = default)
    {
        var subscriptions = await _subscriptions.ListByTenantAsync(tenantId, ct);
        if (subscriptions.Count == 0)
        {
            _logger.LogDebug("No push subscriptions for tenant {TenantId}.", tenantId.Value);
            return;
        }

        if (string.IsNullOrWhiteSpace(_options.VapidPublicKey)
            || string.IsNullOrWhiteSpace(_options.VapidPrivateKey))
        {
            _logger.LogWarning(
                "WebPushNotifier: VAPID keys missing; falling back to log-only for {Count} subscription(s).",
                subscriptions.Count);
        }

        // Best-effort demo-compatible send: log payload JSON browsers expect.
        var payload = System.Text.Json.JsonSerializer.Serialize(new { title, body, url = "/alerts" });
        foreach (var sub in subscriptions)
        {
            _logger.LogInformation(
                "WebPush (stub) to {Endpoint}: {Payload}",
                sub.Endpoint,
                payload);
        }

        await Task.CompletedTask;
    }
}
