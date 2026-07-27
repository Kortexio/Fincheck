using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;

namespace Fincheck.Infrastructure.Security;

/// <summary>
/// Cedar-like PDP stub: evaluates Permission against the subject's Role via role.Can(permission).
/// </summary>
public sealed class PermissionAuthorizationService : IAuthorizationService
{
    public const string PolicyId = "role-rbac-v1";

    private readonly IMembershipResolver _membershipResolver;
    private readonly IRoleRepository _roles;

    public PermissionAuthorizationService(IMembershipResolver membershipResolver, IRoleRepository roles)
    {
        _membershipResolver = membershipResolver;
        _roles = roles;
    }

    public async Task<AuthorizationDecision> EvaluateAsync(AccessRequest request, CancellationToken ct = default)
    {
        if (request.TenantId is null)
        {
            return new AuthorizationDecision(false, PolicyId, "Tenant context is required.");
        }

        var membership = await _membershipResolver.ResolveAsync(request.SubjectExternalId, request.TenantId.Value, ct);
        if (membership is null)
        {
            return new AuthorizationDecision(false, PolicyId, "No membership for subject in tenant.");
        }

        if (membership.Status != MembershipStatus.Active)
        {
            return new AuthorizationDecision(false, PolicyId, $"Membership status is {membership.Status}.");
        }

        var role = await _roles.GetByIdAsync(membership.RoleId, request.TenantId.Value, ct);
        if (role is null)
        {
            return new AuthorizationDecision(false, PolicyId, "Role not found.");
        }

        if (!role.Can(request.Permission))
        {
            return new AuthorizationDecision(
                false,
                PolicyId,
                $"Role '{role.Name}' lacks permission {request.Permission}.");
        }

        return new AuthorizationDecision(true, PolicyId, "Permitted by role RBAC.");
    }
}
