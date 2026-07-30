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
    private readonly ITenancySettings _tenancy;
    private readonly IUserTenantPreferenceStore _tenantPreference;
    private readonly IUnitOfWork _uow;

    public RegisterTenantCommandHandler(
        ITenantRepository tenants,
        ICompanyRepository companies,
        IRoleRepository roles,
        IMembershipRepository memberships,
        ITenantProvisioning provisioning,
        ICurrentUser currentUser,
        ITenancySettings tenancy,
        IUserTenantPreferenceStore tenantPreference,
        IUnitOfWork uow)
    {
        _tenants = tenants;
        _companies = companies;
        _roles = roles;
        _memberships = memberships;
        _provisioning = provisioning;
        _currentUser = currentUser;
        _tenancy = tenancy;
        _tenantPreference = tenantPreference;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(RegisterTenantCommand request, CancellationToken cancellationToken)
    {
        var emailResult = Email.Create(request.OwnerEmail);
        if (emailResult.IsFailure)
            return Result.Failure<Guid>(emailResult.Error);

        if (!_tenancy.AllowMultipleEntitiesPerUser)
        {
            if (_currentUser.IsAuthenticated)
            {
                var byUser = await _memberships.ListByExternalUserAsync(_currentUser.ExternalId, cancellationToken);
                if (byUser.Any(IsBoundToEntity))
                    return Result.Failure<Guid>(ApplicationErrors.Membership.AlreadyHasEntity);
            }

            var byEmail = await _memberships.ListByEmailAsync(emailResult.Value, cancellationToken);
            if (byEmail.Any(IsBoundToEntity))
                return Result.Failure<Guid>(ApplicationErrors.Membership.AlreadyHasEntity);
        }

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

        if (_currentUser.IsAuthenticated)
            await _tenantPreference.SetDefaultTenantAsync(_currentUser.ExternalId, tenant.Id, cancellationToken);

        return Result.Success(tenant.Id.Value);
    }

    private static bool IsBoundToEntity(Membership membership) =>
        membership.Status is MembershipStatus.Active or MembershipStatus.Invited;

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

/// <summary>True when the authenticated user already belongs to an entity (Active or Invited).</summary>
public sealed record HasBoundEntityQuery : IRequest<Result<bool>>;

public sealed class HasBoundEntityQueryHandler : IRequestHandler<HasBoundEntityQuery, Result<bool>>
{
    private readonly IMembershipRepository _memberships;
    private readonly ICurrentUser _currentUser;
    private readonly ITenancySettings _tenancy;

    public HasBoundEntityQueryHandler(
        IMembershipRepository memberships,
        ICurrentUser currentUser,
        ITenancySettings tenancy)
    {
        _memberships = memberships;
        _currentUser = currentUser;
        _tenancy = tenancy;
    }

    public async Task<Result<bool>> Handle(HasBoundEntityQuery request, CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            return Result.Success(false);

        // Multi-entity mode: onboarding stays open (user may create another entity).
        if (_tenancy.AllowMultipleEntitiesPerUser)
            return Result.Success(false);

        var byUser = await _memberships.ListByExternalUserAsync(_currentUser.ExternalId, cancellationToken);
        if (byUser.Any(m => m.Status is MembershipStatus.Active or MembershipStatus.Invited))
            return Result.Success(true);

        if (!string.IsNullOrWhiteSpace(_currentUser.Email))
        {
            var emailResult = Email.Create(_currentUser.Email);
            if (emailResult.IsSuccess)
            {
                var byEmail = await _memberships.ListByEmailAsync(emailResult.Value, cancellationToken);
                if (byEmail.Any(m => m.Status is MembershipStatus.Active or MembershipStatus.Invited))
                    return Result.Success(true);
            }
        }

        return Result.Success(false);
    }
}

public sealed record ListMyEntitiesQuery : IRequest<Result<IReadOnlyList<MyEntityDto>>>;

public sealed class ListMyEntitiesQueryHandler : IRequestHandler<ListMyEntitiesQuery, Result<IReadOnlyList<MyEntityDto>>>
{
    private readonly IMembershipRepository _memberships;
    private readonly ITenantRepository _tenants;
    private readonly ICompanyRepository _companies;
    private readonly IRoleRepository _roles;
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;

    public ListMyEntitiesQueryHandler(
        IMembershipRepository memberships,
        ITenantRepository tenants,
        ICompanyRepository companies,
        IRoleRepository roles,
        ICurrentUser currentUser,
        ITenantContext tenantContext)
    {
        _memberships = memberships;
        _tenants = tenants;
        _companies = companies;
        _roles = roles;
        _currentUser = currentUser;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<MyEntityDto>>> Handle(
        ListMyEntitiesQuery request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            return Result.Failure<IReadOnlyList<MyEntityDto>>(ApplicationErrors.Common.Unauthorized);

        var byUser = await _memberships.ListByExternalUserAsync(_currentUser.ExternalId, cancellationToken);
        IReadOnlyList<Membership> byEmail = Array.Empty<Membership>();
        if (!string.IsNullOrWhiteSpace(_currentUser.Email))
        {
            var emailResult = Email.Create(_currentUser.Email);
            if (emailResult.IsSuccess)
                byEmail = await _memberships.ListByEmailAsync(emailResult.Value, cancellationToken);
        }

        var memberships = byUser
            .Concat(byEmail)
            .Where(m => m.Status is MembershipStatus.Active or MembershipStatus.Invited)
            .GroupBy(m => m.TenantId.Value)
            .Select(g => g.First())
            .ToList();

        var result = new List<MyEntityDto>();
        foreach (var membership in memberships)
        {
            var tenant = await _tenants.GetByIdAsync(membership.TenantId, cancellationToken);
            if (tenant is null)
                continue;

            var company = await _companies.GetByTenantAsync(membership.TenantId, cancellationToken);
            var role = await _roles.GetByIdAsync(membership.RoleId, membership.TenantId, cancellationToken);
            var isCurrent = _tenantContext.HasTenant && _tenantContext.TenantId == membership.TenantId;

            result.Add(new MyEntityDto(
                membership.TenantId.Value,
                company?.Name ?? tenant.Name,
                role?.Name ?? "—",
                membership.Status.ToString(),
                isCurrent));
        }

        return Result.Success<IReadOnlyList<MyEntityDto>>(
            result.OrderByDescending(x => x.IsCurrent).ThenBy(x => x.Name).ToList());
    }
}

public sealed record SwitchEntityCommand(Guid TenantId) : IRequest<Result>;

public sealed class SwitchEntityCommandHandler : IRequestHandler<SwitchEntityCommand, Result>
{
    private readonly IMembershipRepository _memberships;
    private readonly ITenantRepository _tenants;
    private readonly ICurrentUser _currentUser;
    private readonly IUserTenantPreferenceStore _tenantPreference;

    public SwitchEntityCommandHandler(
        IMembershipRepository memberships,
        ITenantRepository tenants,
        ICurrentUser currentUser,
        IUserTenantPreferenceStore tenantPreference)
    {
        _memberships = memberships;
        _tenants = tenants;
        _currentUser = currentUser;
        _tenantPreference = tenantPreference;
    }

    public async Task<Result> Handle(SwitchEntityCommand request, CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            return Result.Failure(ApplicationErrors.Common.Unauthorized);

        var tenantId = TenantId.From(request.TenantId);
        var membership = await _memberships.GetByExternalUserAsync(
            _currentUser.ExternalId,
            tenantId,
            cancellationToken);

        if (membership is null || membership.Status != MembershipStatus.Active)
        {
            if (!string.IsNullOrWhiteSpace(_currentUser.Email))
            {
                var emailResult = Email.Create(_currentUser.Email);
                if (emailResult.IsSuccess)
                {
                    var byEmail = await _memberships.ListByEmailAsync(emailResult.Value, cancellationToken);
                    membership = byEmail.FirstOrDefault(m =>
                        m.TenantId == tenantId && m.Status == MembershipStatus.Active);
                }
            }
        }

        if (membership is null || membership.Status != MembershipStatus.Active)
            return Result.Failure(ApplicationErrors.Membership.NotFound);

        var tenant = await _tenants.GetByIdAsync(tenantId, cancellationToken);
        if (tenant is null)
            return Result.Failure(ApplicationErrors.Tenant.NotFound);

        var pref = await _tenantPreference.SetDefaultTenantAsync(
            _currentUser.ExternalId,
            tenantId,
            cancellationToken);
        if (pref.IsFailure)
            return pref;

        return Result.Success();
    }
}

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
