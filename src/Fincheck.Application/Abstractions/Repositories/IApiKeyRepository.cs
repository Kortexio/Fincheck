using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IApiKeyRepository
{
    Task AddAsync(ApiKey key, CancellationToken ct = default);
    Task<ApiKey?> GetByIdAsync(ApiKeyId id, TenantId tenantId, CancellationToken ct = default);
    Task<ApiKey?> GetByHashAsync(string keyHash, CancellationToken ct = default);
    Task<IReadOnlyList<ApiKey>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task UpdateAsync(ApiKey key, CancellationToken ct = default);
}
