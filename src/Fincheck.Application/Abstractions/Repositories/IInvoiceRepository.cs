using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IInvoiceRepository
{
    Task<Invoice?> GetByIdAsync(InvoiceId id, TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Invoice>> GetPendingReviewAsync(TenantId tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Invoice>> ListAsync(TenantId tenantId, InvoiceStatus? status, DateOnly? dueBefore, CancellationToken ct = default);
    Task<IReadOnlyList<Invoice>> GetAccountsPayableAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(Invoice invoice, CancellationToken ct = default);
}
