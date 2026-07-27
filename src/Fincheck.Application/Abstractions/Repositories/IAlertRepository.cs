using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IAlertRepository
{
    Task<Alert?> GetByIdAsync(AlertId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Alert>> ListAsync(TenantId tenantId, bool? unreadOnly, CancellationToken ct = default);
    Task AddAsync(Alert alert, CancellationToken ct = default);
}
