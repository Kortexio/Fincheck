using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Infrastructure.Identity;

public sealed class MembershipResolver : IMembershipResolver
{
    private readonly IMembershipRepository _memberships;

    public MembershipResolver(IMembershipRepository memberships) => _memberships = memberships;

    public Task<Membership?> ResolveAsync(ExternalUserId externalId, TenantId tenantId, CancellationToken ct = default) =>
        _memberships.GetByExternalUserAsync(externalId, tenantId, ct);
}
