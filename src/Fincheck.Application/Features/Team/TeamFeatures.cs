using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Team;

[RequirePermission(Permission.ManageTeam)]
public sealed record InviteMemberCommand(string Email, string RoleName) : IRequest<Result<Guid>>;

public sealed class InviteMemberCommandHandler : IRequestHandler<InviteMemberCommand, Result<Guid>>
{
    private readonly IMembershipRepository _memberships;
    private readonly IRoleRepository _roles;
    private readonly ITenantContext _tenantContext;
    private readonly IEmailSender _emailSender;
    private readonly ITenancySettings _tenancy;
    private readonly IUnitOfWork _uow;

    public InviteMemberCommandHandler(
        IMembershipRepository memberships,
        IRoleRepository roles,
        ITenantContext tenantContext,
        IEmailSender emailSender,
        ITenancySettings tenancy,
        IUnitOfWork uow)
    {
        _memberships = memberships;
        _roles = roles;
        _tenantContext = tenantContext;
        _emailSender = emailSender;
        _tenancy = tenancy;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(InviteMemberCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var emailResult = Email.Create(request.Email);
        if (emailResult.IsFailure)
            return Result.Failure<Guid>(emailResult.Error);

        var role = await _roles.GetByNameAsync(request.RoleName, _tenantContext.TenantId, cancellationToken);
        if (role is null)
            return Result.Failure<Guid>(ApplicationErrors.Membership.RoleNotFound);

        var existingByEmail = await _memberships.ListByEmailAsync(emailResult.Value, cancellationToken);

        if (existingByEmail.Any(m =>
                m.TenantId == _tenantContext.TenantId
                && m.Status is MembershipStatus.Active or MembershipStatus.Invited))
            return Result.Failure<Guid>(ApplicationErrors.Membership.AlreadyMember);

        if (!_tenancy.AllowMultipleEntitiesPerUser)
        {
            if (existingByEmail.Any(m =>
                    m.Status is MembershipStatus.Active or MembershipStatus.Invited
                    && m.TenantId != _tenantContext.TenantId))
                return Result.Failure<Guid>(ApplicationErrors.Membership.InviteeAlreadyHasEntity);

            var byExternal = await _memberships.ListByExternalUserAsync(
                new ExternalUserId(emailResult.Value.Value),
                cancellationToken);
            if (byExternal.Any(m =>
                    m.Status is MembershipStatus.Active or MembershipStatus.Invited
                    && m.TenantId != _tenantContext.TenantId))
                return Result.Failure<Guid>(ApplicationErrors.Membership.InviteeAlreadyHasEntity);
        }

        var membership = Membership.Invite(
            _tenantContext.TenantId,
            new ExternalUserId(emailResult.Value.Value),
            emailResult.Value,
            role.Id);

        await _memberships.AddAsync(membership, cancellationToken);
        await _emailSender.SendAsync(
            new Abstractions.Models.EmailMessage(
                emailResult.Value.Value,
                "Convite Fincheck",
                $"Foi convidado para a equipa com o perfil {role.Name}."),
            cancellationToken);

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(membership.Id.Value);
    }
}

[RequirePermission(Permission.ManageTeam)]
public sealed record ListMembersQuery : IRequest<Result<IReadOnlyList<MembershipDto>>>;

public sealed class ListMembersQueryHandler : IRequestHandler<ListMembersQuery, Result<IReadOnlyList<MembershipDto>>>
{
    private readonly IMembershipRepository _memberships;
    private readonly IRoleRepository _roles;
    private readonly ITenantContext _tenantContext;

    public ListMembersQueryHandler(
        IMembershipRepository memberships,
        IRoleRepository roles,
        ITenantContext tenantContext)
    {
        _memberships = memberships;
        _roles = roles;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<MembershipDto>>> Handle(ListMembersQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<MembershipDto>>(ApplicationErrors.Common.TenantRequired);

        var members = await _memberships.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var roles = (await _roles.ListByTenantAsync(_tenantContext.TenantId, cancellationToken))
            .ToDictionary(r => r.Id.Value);

        var dtos = members.Select(m =>
        {
            roles.TryGetValue(m.RoleId.Value, out var role);
            return new MembershipDto(
                m.Id.Value,
                m.Email.Value,
                m.ExternalId.Value,
                m.RoleId.Value,
                role?.Name ?? string.Empty,
                m.Status.ToString());
        }).ToList();

        return Result.Success<IReadOnlyList<MembershipDto>>(dtos);
    }
}

[RequirePermission(Permission.ManageTeam)]
public sealed record ChangeMemberRoleCommand(Guid MembershipId, string RoleName) : IRequest<Result>;

public sealed class ChangeMemberRoleCommandHandler : IRequestHandler<ChangeMemberRoleCommand, Result>
{
    private readonly IMembershipRepository _memberships;
    private readonly IRoleRepository _roles;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ChangeMemberRoleCommandHandler(
        IMembershipRepository memberships,
        IRoleRepository roles,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _memberships = memberships;
        _roles = roles;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(ChangeMemberRoleCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var membership = await _memberships.GetByIdAsync(
            MembershipId.From(request.MembershipId),
            _tenantContext.TenantId,
            cancellationToken);

        if (membership is null)
            return Result.Failure(ApplicationErrors.Membership.NotFound);

        var role = await _roles.GetByNameAsync(request.RoleName, _tenantContext.TenantId, cancellationToken);
        if (role is null)
            return Result.Failure(ApplicationErrors.Membership.RoleNotFound);

        membership.ChangeRole(role.Id);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
