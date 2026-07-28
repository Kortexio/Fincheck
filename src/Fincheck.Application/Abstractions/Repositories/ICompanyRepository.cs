using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface ICompanyRepository
{
    Task<Company?> GetByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(Company company, CancellationToken ct = default);
}
