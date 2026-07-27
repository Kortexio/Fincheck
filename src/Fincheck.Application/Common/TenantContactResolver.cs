using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Common;

public static class TenantContactResolver
{
    public static async Task<string?> ResolveOwnerOrAdminEmailAsync(
        TenantId tenantId,
        IMembershipRepository memberships,
        IRoleRepository roles,
        CancellationToken ct = default)
    {
        var members = await memberships.ListByTenantAsync(tenantId, ct);
        var roleList = await roles.ListByTenantAsync(tenantId, ct);
        var ownerOrAdmin = roleList
            .Where(r => r.Name is SystemRoleSeeder.Owner or SystemRoleSeeder.Admin)
            .Select(r => r.Id)
            .ToHashSet();

        var member = members
            .Where(m => m.Status == MembershipStatus.Active && ownerOrAdmin.Contains(m.RoleId))
            .OrderBy(m => roleList.FirstOrDefault(r => r.Id == m.RoleId)?.Name == SystemRoleSeeder.Owner ? 0 : 1)
            .FirstOrDefault()
            ?? members.FirstOrDefault(m => m.Status == MembershipStatus.Active);

        return member?.Email.Value;
    }
}
