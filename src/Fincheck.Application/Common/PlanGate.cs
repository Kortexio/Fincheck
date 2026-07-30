using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Shared;

namespace Fincheck.Application.Common;

/// <summary>
/// Default <see cref="IPlanGate"/> implementation: blocks premium actions when the tenant's
/// <see cref="TenantStatus"/> is not <see cref="TenantStatus.Active"/> (e.g. suspended for non-payment).
/// </summary>
public sealed class PlanGate : IPlanGate
{
    private readonly ITenantContext _tenantContext;
    private readonly ITenantRepository _tenants;

    public PlanGate(ITenantContext tenantContext, ITenantRepository tenants)
    {
        _tenantContext = tenantContext;
        _tenants = tenants;
    }

    public async Task<Result> EnsureActiveAsync(CancellationToken ct = default)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var tenant = await _tenants.GetByIdAsync(_tenantContext.TenantId, ct);
        if (tenant is null)
            return Result.Failure(ApplicationErrors.Tenant.NotFound);

        return tenant.Status == TenantStatus.Active
            ? Result.Success()
            : Result.Failure(ApplicationErrors.Tenant.Suspended);
    }
}
