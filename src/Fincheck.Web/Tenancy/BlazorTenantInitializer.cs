using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Fincheck.Web.Tenancy;

/// <summary>
/// Initializes TenantContext for Blazor Server circuits (where HTTP middleware alone is insufficient).
/// </summary>
public sealed class BlazorTenantInitializer
{
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMembershipRepository _memberships;
    private readonly ITenantRepository _tenants;
    private readonly TenantContext _tenantContext;
    private readonly IDbWorkSerializer _dbWork;

    public BlazorTenantInitializer(
        AuthenticationStateProvider authStateProvider,
        UserManager<ApplicationUser> userManager,
        IMembershipRepository memberships,
        ITenantRepository tenants,
        TenantContext tenantContext,
        IDbWorkSerializer dbWork)
    {
        _authStateProvider = authStateProvider;
        _userManager = userManager;
        _memberships = memberships;
        _tenants = tenants;
        _tenantContext = tenantContext;
        _dbWork = dbWork;
    }

    public Task EnsureAsync(CancellationToken ct = default)
        => _dbWork.SerializeAsync(EnsureCoreAsync, ct);

    private async Task EnsureCoreAsync(CancellationToken ct)
    {
        if (_tenantContext.HasTenant)
            return;

        var auth = await _authStateProvider.GetAuthenticationStateAsync();
        if (auth.User.Identity?.IsAuthenticated != true)
            return;

        var user = await _userManager.GetUserAsync(auth.User);
        if (user is null)
            return;

        var externalId = new ExternalUserId(user.Id);
        TenantId? resolved = null;
        var memberships = await _memberships.ListByExternalUserAsync(externalId, ct);

        if (user.DefaultTenantId is Guid defaultTenantId)
        {
            var preferred = TenantId.From(defaultTenantId);
            if (memberships.Any(m => m.TenantId == preferred && m.Status == MembershipStatus.Active))
                resolved = preferred;
        }

        if (resolved is null)
        {
            var active = memberships.FirstOrDefault(m => m.Status == MembershipStatus.Active);
            if (active is not null)
                resolved = active.TenantId;
        }

        if (resolved is { } tenantId)
        {
            var tenant = await _tenants.GetByIdAsync(tenantId, ct);
            _tenantContext.SetTenant(tenantId, tenant?.SchemaName);
        }
    }
}
