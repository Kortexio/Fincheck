using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Application.Abstractions;

public interface IUserTenantPreferenceStore
{
    Task<Result> SetDefaultTenantAsync(ExternalUserId userId, TenantId tenantId, CancellationToken ct = default);
}
