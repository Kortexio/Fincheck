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
    private readonly TenantContext _tenantContext;

    public BlazorTenantInitializer(
        AuthenticationStateProvider authStateProvider,
        UserManager<ApplicationUser> userManager,
        IMembershipRepository memberships,
        TenantContext tenantContext)
    {
        _authStateProvider = authStateProvider;
        _userManager = userManager;
        _memberships = memberships;
        _tenantContext = tenantContext;
    }

    public async Task EnsureAsync(CancellationToken ct = default)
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

        if (user.DefaultTenantId is Guid defaultTenantId)
        {
            _tenantContext.SetTenant(TenantId.From(defaultTenantId));
            return;
        }

        var active = (await _memberships.ListByExternalUserAsync(externalId, ct))
            .FirstOrDefault(m => m.Status == MembershipStatus.Active);

        if (active is not null)
            _tenantContext.SetTenant(active.TenantId);
    }
}
