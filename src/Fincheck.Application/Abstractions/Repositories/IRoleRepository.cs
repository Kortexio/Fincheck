using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IRoleRepository
{
    Task<Role?> GetByIdAsync(RoleId id, TenantId tenantId, CancellationToken ct = default);
    Task<Role?> GetByNameAsync(string name, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Role>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(Role role, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<Role> roles, CancellationToken ct = default);
}
