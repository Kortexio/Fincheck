using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IPushSubscriptionRepository
{
    Task<PushSubscription?> GetByEndpointAsync(TenantId tenantId, string endpoint, CancellationToken ct = default);
    Task<IReadOnlyList<PushSubscription>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(PushSubscription subscription, CancellationToken ct = default);
    Task RemoveAsync(PushSubscription subscription, CancellationToken ct = default);
}
