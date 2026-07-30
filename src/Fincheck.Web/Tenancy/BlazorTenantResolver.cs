using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace Fincheck.Web.Tenancy;

public sealed class BlazorTenantResolver : ITenantResolver
{
    private readonly TenantContext _tenantContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMembershipRepository _memberships;
    private readonly ITenantRepository _tenants;

    public BlazorTenantResolver(
        TenantContext tenantContext,
        IHttpContextAccessor httpContextAccessor,
        AuthenticationStateProvider authStateProvider,
        UserManager<ApplicationUser> userManager,
        IMembershipRepository memberships,
        ITenantRepository tenants)
    {
        _tenantContext = tenantContext;
        _httpContextAccessor = httpContextAccessor;
        _authStateProvider = authStateProvider;
        _userManager = userManager;
        _memberships = memberships;
        _tenants = tenants;
    }

    public async Task EnsureTenantAsync(CancellationToken cancellationToken = default)
    {
        if (_tenantContext.HasTenant)
            return;

        ApplicationUser? user = null;

        var httpUser = _httpContextAccessor.HttpContext?.User;
        if (httpUser?.Identity?.IsAuthenticated == true)
            user = await _userManager.GetUserAsync(httpUser);

        if (user is null)
        {
            var auth = await _authStateProvider.GetAuthenticationStateAsync();
            if (auth.User.Identity?.IsAuthenticated == true)
                user = await _userManager.GetUserAsync(auth.User);
        }

        if (user is null)
            return;

        var externalId = new ExternalUserId(user.Id);
        TenantId? resolved = null;
        var memberships = await _memberships.ListByExternalUserAsync(externalId, cancellationToken);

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
            var tenant = await _tenants.GetByIdAsync(tenantId, cancellationToken);
            _tenantContext.SetTenant(tenantId, tenant?.SchemaName);
        }
    }
}
