using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IAlertRuleRepository
{
    Task<AlertRule?> GetByIdAsync(AlertRuleId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<AlertRule>> ListEnabledAsync(TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<AlertRule>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(AlertRule rule, CancellationToken ct = default);
}
