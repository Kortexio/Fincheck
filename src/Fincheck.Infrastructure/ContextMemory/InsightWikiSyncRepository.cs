using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Infrastructure.ContextMemory;

/// <summary>Persists insights to EF and mirrors them into the ContextMemory tenant wiki.</summary>
public sealed class InsightWikiSyncRepository : IAiInsightRepository
{
    private readonly IAiInsightRepository _inner;
    private readonly IContextMemoryClient _memory;

    public InsightWikiSyncRepository(IAiInsightRepository inner, IContextMemoryClient memory)
    {
        _inner = inner;
        _memory = memory;
    }

    public Task<AiInsight?> GetByIdAsync(AiInsightId id, TenantId tenantId, CancellationToken ct = default) =>
        _inner.GetByIdAsync(id, tenantId, ct);

    public Task<IReadOnlyList<AiInsight>> ListAsync(
        TenantId tenantId,
        AiInsightType? type = null,
        bool includeDismissed = false,
        CancellationToken ct = default) =>
        _inner.ListAsync(tenantId, type, includeDismissed, ct);

    public async Task AddAsync(AiInsight insight, CancellationToken ct = default)
    {
        await _inner.AddAsync(insight, ct).ConfigureAwait(false);
        await _memory.UpsertInsightAsync(insight, ct).ConfigureAwait(false);
    }
}
