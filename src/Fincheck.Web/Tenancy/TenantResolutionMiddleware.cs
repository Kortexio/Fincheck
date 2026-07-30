using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;

namespace Fincheck.Web.Tenancy;

/// <summary>
/// Sets tenant early on HTTP requests. Blazor circuits also resolve lazily via TenantContext.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(
        HttpContext context,
        TenantContext tenantContext,
        UserManager<ApplicationUser> userManager,
        IMembershipRepository memberships,
        ITenantRepository tenants)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user is not null)
            {
                var externalId = new ExternalUserId(user.Id);
                TenantId? resolved = null;
                var userMemberships = await memberships.ListByExternalUserAsync(externalId);

                if (context.Request.Headers.TryGetValue(TenantResolutionHeader.Name, out var headerValues)
                    && Guid.TryParse(headerValues.FirstOrDefault(), out var headerTenantId))
                {
                    var requested = TenantId.From(headerTenantId);
                    var membership = userMemberships.FirstOrDefault(m =>
                        m.TenantId == requested && m.Status == MembershipStatus.Active);
                    if (membership is not null)
                        resolved = requested;
                }
                else if (user.DefaultTenantId is Guid defaultTenantId)
                {
                    var preferred = TenantId.From(defaultTenantId);
                    if (userMemberships.Any(m => m.TenantId == preferred && m.Status == MembershipStatus.Active))
                        resolved = preferred;
                }

                if (resolved is null)
                {
                    var active = userMemberships.FirstOrDefault(m => m.Status == MembershipStatus.Active);
                    if (active is not null)
                        resolved = active.TenantId;
                }

                if (resolved is { } tenantId)
                {
                    var tenant = await tenants.GetByIdAsync(tenantId);
                    tenantContext.SetTenant(tenantId, tenant?.SchemaName);
                }
            }
        }

        await _next(context);
    }
}
