using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class Membership : Entity
{
    private Membership(
        MembershipId id,
        TenantId tenantId,
        ExternalUserId externalId,
        Email email,
        RoleId roleId,
        MembershipStatus status)
    {
        Id = id;
        TenantId = tenantId;
        ExternalId = externalId;
        Email = email;
        RoleId = roleId;
        Status = status;
    }

    public MembershipId Id { get; }
    public TenantId TenantId { get; }
    public ExternalUserId ExternalId { get; }
    public Email Email { get; private set; }
    public RoleId RoleId { get; private set; }
    public MembershipStatus Status { get; private set; }

    public static Membership Invite(
        TenantId tenantId,
        ExternalUserId externalId,
        Email email,
        RoleId roleId)
    {
        return new Membership(
            MembershipId.New(),
            tenantId,
            externalId,
            email,
            roleId,
            MembershipStatus.Invited);
    }

    public Result Activate()
    {
        if (Status is MembershipStatus.Active)
            return DomainErrors.Membership.AlreadyActive;

        if (Status is not (MembershipStatus.Invited or MembershipStatus.Suspended))
            return DomainErrors.Membership.CannotActivate;

        Status = MembershipStatus.Active;
        return Result.Success();
    }

    public Result Suspend()
    {
        if (Status is not MembershipStatus.Active)
            return DomainErrors.Membership.CannotSuspend;

        Status = MembershipStatus.Suspended;
        return Result.Success();
    }

    public void ChangeRole(RoleId roleId) => RoleId = roleId;

    /// <summary>RGPD anonymization — redacts membership email.</summary>
    public void Anonymize()
    {
        Email = Email.Rehydrate($"redacted-{Id.Value:N}@anonymized.local");
        Status = MembershipStatus.Suspended;
    }

    internal static Membership Rehydrate(
        MembershipId id,
        TenantId tenantId,
        ExternalUserId externalId,
        Email email,
        RoleId roleId,
        MembershipStatus status) =>
        new(id, tenantId, externalId, email, roleId, status);
}
