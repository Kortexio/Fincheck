using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

/// <summary>
/// Immutable, append-only access audit entry for regulatory reporting.
/// </summary>
public sealed class AccessAuditLog
{
    private AccessAuditLog(
        AccessAuditLogId id,
        TenantId tenantId,
        MembershipId actorId,
        string action,
        string target,
        Permission? permission,
        string? policyVersionId,
        string reason,
        DateTimeOffset occurredAt)
    {
        Id = id;
        TenantId = tenantId;
        ActorId = actorId;
        Action = action;
        Target = target;
        Permission = permission;
        PolicyVersionId = policyVersionId;
        Reason = reason;
        OccurredAt = occurredAt;
    }

    public AccessAuditLogId Id { get; }
    public TenantId TenantId { get; }
    public MembershipId ActorId { get; }
    public string Action { get; }
    public string Target { get; }
    public Permission? Permission { get; }
    public string? PolicyVersionId { get; }
    public string Reason { get; }
    public DateTimeOffset OccurredAt { get; }

    public static AccessAuditLog Create(
        TenantId tenantId,
        MembershipId actorId,
        string action,
        string target,
        string reason,
        Permission? permission = null,
        string? policyVersionId = null,
        DateTimeOffset? occurredAt = null)
    {
        return new AccessAuditLog(
            AccessAuditLogId.New(),
            tenantId,
            actorId,
            action.Trim(),
            target.Trim(),
            permission,
            policyVersionId,
            reason.Trim(),
            occurredAt ?? DateTimeOffset.UtcNow);
    }

    internal static AccessAuditLog Rehydrate(
        AccessAuditLogId id,
        TenantId tenantId,
        MembershipId actorId,
        string action,
        string target,
        Permission? permission,
        string? policyVersionId,
        string reason,
        DateTimeOffset occurredAt) =>
        new(id, tenantId, actorId, action, target, permission, policyVersionId, reason, occurredAt);
}
