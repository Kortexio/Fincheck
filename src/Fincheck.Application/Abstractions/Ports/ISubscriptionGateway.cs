using Fincheck.Application.Abstractions.Models;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface ISubscriptionGateway
{
    Task<CheckoutSession> StartCheckoutAsync(TenantId tenantId, SubscriptionPlan plan, CancellationToken ct = default);

    Task<SubscriptionStatusInfo> GetStatusAsync(TenantId tenantId, CancellationToken ct = default);

    Task CancelAsync(TenantId tenantId, CancellationToken ct = default);
}
