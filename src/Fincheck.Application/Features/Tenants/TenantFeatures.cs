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
    string OwnerPassword,
    string? LegalName = null,
    string? Nif = null,
    string? AddressLine = null,
    string? City = null,
    string? PostalCode = null,
    string? Country = null,
    string? Phone = null,
    string? ContactEmail = null,
    EntityType EntityType = EntityType.Company) : IRequest<Result<Guid>>;

public sealed class RegisterTenantCommandHandler : IRequestHandler<RegisterTenantCommand, Result<Guid>>
{
    private readonly ITenantRepository _tenants;
    private readonly ICompanyRepository _companies;
    private readonly IRoleRepository _roles;
    private readonly IMembershipRepository _memberships;
    private readonly ITenantProvisioning _provisioning;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _uow;

    public RegisterTenantCommandHandler(
        ITenantRepository tenants,
        ICompanyRepository companies,
        IRoleRepository roles,
        IMembershipRepository memberships,
        ITenantProvisioning provisioning,
        ICurrentUser currentUser,
        IUnitOfWork uow)
    {
        _tenants = tenants;
        _companies = companies;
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
        var companyResult = Company.Create(
            tenant.Id,
            request.CompanyName,
            request.LegalName,
            request.Nif,
            request.AddressLine,
            request.City,
            request.PostalCode,
            request.Country,
            request.Phone,
            request.ContactEmail ?? request.OwnerEmail,
            request.EntityType);
        if (companyResult.IsFailure)
            return Result.Failure<Guid>(companyResult.Error);

        var company = companyResult.Value;
        var seed = ToSeed(company);

        await _tenants.AddAsync(tenant, cancellationToken);
        await _companies.AddAsync(company, cancellationToken);
        await _provisioning.ProvisionSchemaAsync(tenant.Id, tenant.SchemaName, seed, cancellationToken);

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

    internal static CompanyProfileSeed ToSeed(Company company) =>
        new(
            company.Name,
            company.LegalName,
            company.Nif?.Value,
            company.AddressLine,
            company.City,
            company.PostalCode,
            company.Country,
            company.Phone,
            company.ContactEmail,
            company.Id.Value,
            (int)company.EntityType);
}

[RequirePermission(Permission.ManageSettings)]
public sealed record UpdateTenantProfileCommand(
    string CompanyName,
    string? LegalName,
    string? Nif,
    string? AddressLine,
    string? City,
    string? PostalCode,
    string? Country,
    string? Phone,
    string? ContactEmail,
    EntityType EntityType = EntityType.Company) : IRequest<Result>;

public sealed class UpdateTenantProfileCommandHandler : IRequestHandler<UpdateTenantProfileCommand, Result>
{
    private readonly ITenantRepository _tenants;
    private readonly ICompanyRepository _companies;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UpdateTenantProfileCommandHandler(
        ITenantRepository tenants,
        ICompanyRepository companies,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _tenants = tenants;
        _companies = companies;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(UpdateTenantProfileCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return ApplicationErrors.Common.TenantRequired;

        var tenant = await _tenants.GetByIdAsync(_tenantContext.TenantId, cancellationToken);
        if (tenant is null)
            return ApplicationErrors.Tenant.NotFound;

        var company = await _companies.GetByTenantAsync(_tenantContext.TenantId, cancellationToken);
        if (company is null)
        {
            var created = Company.Create(
                _tenantContext.TenantId,
                request.CompanyName,
                request.LegalName,
                request.Nif,
                request.AddressLine,
                request.City,
                request.PostalCode,
                request.Country,
                request.Phone,
                request.ContactEmail,
                request.EntityType);
            if (created.IsFailure)
                return created.Error;
            await _companies.AddAsync(created.Value, cancellationToken);
        }
        else
        {
            var update = company.UpdateProfile(
                request.CompanyName,
                request.LegalName,
                request.Nif,
                request.AddressLine,
                request.City,
                request.PostalCode,
                request.Country,
                request.Phone,
                request.ContactEmail,
                request.EntityType);
            if (update.IsFailure)
                return update;
        }

        var rename = tenant.Rename(request.CompanyName);
        if (rename.IsFailure)
            return rename;

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageSettings)]
public sealed record GetCurrentTenantQuery : IRequest<Result<TenantDto>>;

public sealed class GetCurrentTenantQueryHandler : IRequestHandler<GetCurrentTenantQuery, Result<TenantDto>>
{
    private readonly ITenantRepository _tenants;
    private readonly ICompanyRepository _companies;
    private readonly ITenantContext _tenantContext;
    private readonly IIngestionMailbox _ingestionMailbox;

    public GetCurrentTenantQueryHandler(
        ITenantRepository tenants,
        ICompanyRepository companies,
        ITenantContext tenantContext,
        IIngestionMailbox ingestionMailbox)
    {
        _tenants = tenants;
        _companies = companies;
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

        var company = await _companies.GetByTenantAsync(_tenantContext.TenantId, cancellationToken);
        return Result.Success(Map(tenant, company, _ingestionMailbox.FormatAddress(tenant.SchemaName)));
    }

    internal static TenantDto Map(Tenant tenant, Company? company, string? ingestionEmail) =>
        new(
            tenant.Id.Value,
            company?.Name ?? tenant.Name,
            tenant.SchemaName,
            tenant.Plan,
            tenant.Status.ToString(),
            tenant.CreatedAt,
            ingestionEmail,
            company?.LegalName,
            company?.Nif?.Value,
            company?.AddressLine,
            company?.City,
            company?.PostalCode,
            company?.Country,
            company?.Phone,
            company?.ContactEmail,
            company?.EntityType ?? EntityType.Company);
}
