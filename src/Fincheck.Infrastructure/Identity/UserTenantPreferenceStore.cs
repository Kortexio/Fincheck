using Fincheck.Application.Abstractions;
using Fincheck.Application.Common;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using Microsoft.AspNetCore.Identity;

namespace Fincheck.Infrastructure.Identity;

public sealed class UserTenantPreferenceStore(UserManager<ApplicationUser> userManager) : IUserTenantPreferenceStore
{
    public async Task<Result> SetDefaultTenantAsync(
        ExternalUserId userId,
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.Value);
        if (user is null)
            return Result.Failure(ApplicationErrors.Common.Unauthorized);

        user.DefaultTenantId = tenantId.Value;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            var detail = string.Join("; ", result.Errors.Select(e => e.Description));
            return Result.Failure(Error.Validation("User.DefaultTenant", detail));
        }

        return Result.Success();
    }
}
