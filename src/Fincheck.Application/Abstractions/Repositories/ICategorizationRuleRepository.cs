using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface ICategorizationRuleRepository
{
    Task<CategorizationRule?> GetByIdAsync(CategorizationRuleId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<CategorizationRule>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<CategorizationRule>> ListEnabledAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(CategorizationRule rule, CancellationToken ct = default);
    Task DeleteAsync(CategorizationRule rule, CancellationToken ct = default);
}
