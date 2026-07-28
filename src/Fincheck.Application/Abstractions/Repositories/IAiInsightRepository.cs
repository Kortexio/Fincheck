using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IAiInsightRepository
{
    Task<AiInsight?> GetByIdAsync(AiInsightId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<AiInsight>> ListAsync(
        TenantId tenantId,
        AiInsightType? type = null,
        bool includeDismissed = false,
        CancellationToken ct = default);
    Task AddAsync(AiInsight insight, CancellationToken ct = default);
}
