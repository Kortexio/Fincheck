using Fincheck.Domain.Common;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class PushSubscription : Entity
{
    private PushSubscription(
        PushSubscriptionId id,
        TenantId tenantId,
        string userExternalId,
        string endpoint,
        string p256dh,
        string auth,
        DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        UserExternalId = userExternalId;
        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        CreatedAt = createdAt;
    }

    public PushSubscriptionId Id { get; }
    public TenantId TenantId { get; }
    public string UserExternalId { get; }
    public string Endpoint { get; private set; }
    public string P256dh { get; private set; }
    public string Auth { get; private set; }
    public DateTimeOffset CreatedAt { get; }

    public static PushSubscription Create(
        TenantId tenantId,
        string userExternalId,
        string endpoint,
        string p256dh,
        string auth)
    {
        return new PushSubscription(
            PushSubscriptionId.New(),
            tenantId,
            userExternalId.Trim(),
            endpoint.Trim(),
            p256dh.Trim(),
            auth.Trim(),
            DateTimeOffset.UtcNow);
    }

    public void UpdateKeys(string p256dh, string auth)
    {
        P256dh = p256dh.Trim();
        Auth = auth.Trim();
    }

    internal static PushSubscription Rehydrate(
        PushSubscriptionId id,
        TenantId tenantId,
        string userExternalId,
        string endpoint,
        string p256dh,
        string auth,
        DateTimeOffset createdAt) =>
        new(id, tenantId, userExternalId, endpoint, p256dh, auth, createdAt);
}
