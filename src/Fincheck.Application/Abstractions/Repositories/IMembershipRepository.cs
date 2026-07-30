using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IMembershipRepository
{
    Task<Membership?> GetByIdAsync(MembershipId id, TenantId tenantId, CancellationToken ct = default);
    Task<Membership?> GetByExternalUserAsync(ExternalUserId externalId, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Membership>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Membership>> ListByExternalUserAsync(ExternalUserId externalId, CancellationToken ct = default);
    Task<IReadOnlyList<Membership>> ListByEmailAsync(Email email, CancellationToken ct = default);
    Task AddAsync(Membership membership, CancellationToken ct = default);
}
