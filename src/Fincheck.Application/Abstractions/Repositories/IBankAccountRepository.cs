using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IBankAccountRepository
{
    Task<BankAccount?> GetByIdAsync(BankAccountId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<BankAccount>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(BankAccount account, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<BankAccount> accounts, CancellationToken ct = default);
    Task DeleteAsync(BankAccountId id, TenantId tenantId, CancellationToken ct = default);
}
