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
        IMembershipRepository memberships)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user is not null)
            {
                var externalId = new ExternalUserId(user.Id);

                if (context.Request.Headers.TryGetValue(TenantResolutionHeader.Name, out var headerValues)
                    && Guid.TryParse(headerValues.FirstOrDefault(), out var headerTenantId))
                {
                    var requested = TenantId.From(headerTenantId);
                    var membership = await memberships.GetByExternalUserAsync(externalId, requested);
                    if (membership is not null && membership.Status == MembershipStatus.Active)
                        tenantContext.SetTenant(requested);
                }
                else if (user.DefaultTenantId is Guid defaultTenantId)
                {
                    tenantContext.SetTenant(TenantId.From(defaultTenantId));
                }
                else
                {
                    var active = (await memberships.ListByExternalUserAsync(externalId))
                        .FirstOrDefault(m => m.Status == MembershipStatus.Active);

                    if (active is not null)
                        tenantContext.SetTenant(active.TenantId);
                }
            }
        }

        await _next(context);
    }
}
