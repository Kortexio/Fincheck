using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface ISupplierRepository
{
    Task<Supplier?> GetByIdAsync(SupplierId id, TenantId tenantId, CancellationToken ct = default);
    Task<Supplier?> FindByNameOrNifAsync(TenantId tenantId, string name, Nif? nif, CancellationToken ct = default);
    Task<IReadOnlyList<Supplier>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(Supplier supplier, CancellationToken ct = default);
}
