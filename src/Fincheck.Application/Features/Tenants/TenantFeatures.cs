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

namespace Fincheck.Application.Features.Tenants;

public sealed record RegisterTenantCommand(
    string CompanyName,
    string OwnerEmail,
    string OwnerPassword) : IRequest<Result<Guid>>;

public sealed class RegisterTenantCommandHandler : IRequestHandler<RegisterTenantCommand, Result<Guid>>
{
    private readonly ITenantRepository _tenants;
    private readonly IRoleRepository _roles;
    private readonly IMembershipRepository _memberships;
    private readonly ITenantProvisioning _provisioning;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _uow;

    public RegisterTenantCommandHandler(
        ITenantRepository tenants,
        IRoleRepository roles,
        IMembershipRepository memberships,
        ITenantProvisioning provisioning,
        ICurrentUser currentUser,
        IUnitOfWork uow)
    {
        _tenants = tenants;
        _roles = roles;
        _memberships = memberships;
        _provisioning = provisioning;
        _currentUser = currentUser;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(RegisterTenantCommand request, CancellationToken cancellationToken)
    {
        var emailResult = Email.Create(request.OwnerEmail);
        if (emailResult.IsFailure)
            return Result.Failure<Guid>(emailResult.Error);

        var schemaName = _provisioning.GenerateSchemaName(request.CompanyName);
        var tenantResult = Tenant.Create(request.CompanyName, schemaName);
        if (tenantResult.IsFailure)
            return Result.Failure<Guid>(tenantResult.Error);

        var tenant = tenantResult.Value;
        await _tenants.AddAsync(tenant, cancellationToken);
        await _provisioning.ProvisionSchemaAsync(tenant.Id, tenant.SchemaName, cancellationToken);

        var systemRoles = new List<Role>();
        foreach (var (name, permissions) in SystemRoleSeeder.Definitions)
        {
            var roleResult = Role.Create(tenant.Id, name, permissions, isSystem: true);
            if (roleResult.IsFailure)
                return Result.Failure<Guid>(roleResult.Error);

            systemRoles.Add(roleResult.Value);
        }

        await _roles.AddRangeAsync(systemRoles, cancellationToken);

        var ownerRole = systemRoles.First(r => r.Name == SystemRoleSeeder.Owner);
        var externalId = _currentUser.IsAuthenticated
            ? _currentUser.ExternalId
            : new ExternalUserId(emailResult.Value.Value);

        var membership = Membership.Invite(tenant.Id, externalId, emailResult.Value, ownerRole.Id);
        membership.Activate();
        await _memberships.AddAsync(membership, cancellationToken);

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(tenant.Id.Value);
    }
}

[RequirePermission(Permission.ManageSettings)]
public sealed record GetCurrentTenantQuery : IRequest<Result<TenantDto>>;

public sealed class GetCurrentTenantQueryHandler : IRequestHandler<GetCurrentTenantQuery, Result<TenantDto>>
{
    private readonly ITenantRepository _tenants;
    private readonly ITenantContext _tenantContext;
    private readonly IIngestionMailbox _ingestionMailbox;

    public GetCurrentTenantQueryHandler(
        ITenantRepository tenants,
        ITenantContext tenantContext,
        IIngestionMailbox ingestionMailbox)
    {
        _tenants = tenants;
        _tenantContext = tenantContext;
        _ingestionMailbox = ingestionMailbox;
    }

    public async Task<Result<TenantDto>> Handle(GetCurrentTenantQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<TenantDto>(ApplicationErrors.Common.TenantRequired);

        var tenant = await _tenants.GetByIdAsync(_tenantContext.TenantId, cancellationToken);
        if (tenant is null)
            return Result.Failure<TenantDto>(ApplicationErrors.Tenant.NotFound);

        return Result.Success(new TenantDto(
            tenant.Id.Value,
            tenant.Name,
            tenant.SchemaName,
            tenant.Plan,
            tenant.Status.ToString(),
            tenant.CreatedAt,
            _ingestionMailbox.FormatAddress(tenant.SchemaName)));
    }
}
