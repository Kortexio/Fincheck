using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Application.Abstractions.Repositories;

public sealed record BankTransactionFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    BankAccountId? AccountId = null,
    CategoryId? CategoryId = null,
    string? Search = null,
    bool? AnomaliesOnly = null,
    int Page = 1,
    int PageSize = 50);

public interface IBankTransactionRepository
{
    Task<BankTransaction?> GetByIdAsync(BankTransactionId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<BankTransaction>> ListByIdsAsync(
        TenantId tenantId,
        IReadOnlyList<Guid> ids,
        CancellationToken ct = default);
    Task<PagedResult<BankTransaction>> ListAsync(TenantId tenantId, BankTransactionFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<BankTransaction>> ListUncategorizedAsync(TenantId tenantId, int take, CancellationToken ct = default);
    Task<IReadOnlyList<BankTransaction>> ListByPeriodAsync(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct = default);
    Task AddAsync(BankTransaction transaction, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<BankTransaction> transactions, CancellationToken ct = default);
}
