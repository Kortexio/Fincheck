using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface ICategoryRepository
{
    Task<Category?> GetByIdAsync(CategoryId id, TenantId tenantId, CancellationToken ct = default);
    Task<Category?> GetByNameAsync(string name, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Category>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(Category category, CancellationToken ct = default);
}
