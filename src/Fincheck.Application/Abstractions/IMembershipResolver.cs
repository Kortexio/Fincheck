using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public interface IMembershipResolver
{
    Task<Membership?> ResolveAsync(ExternalUserId externalId, TenantId tenantId, CancellationToken ct = default);
}
