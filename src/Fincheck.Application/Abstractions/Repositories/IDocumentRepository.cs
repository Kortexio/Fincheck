using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IDocumentRepository
{
    Task<Document?> GetByIdAsync(DocumentId id, TenantId tenantId, CancellationToken ct = default);
    Task<Document?> FindByInvoiceIdAsync(InvoiceId invoiceId, TenantId tenantId, CancellationToken ct = default);
    Task<bool> ExistsByContentHashAsync(TenantId tenantId, string contentHash, CancellationToken ct = default);
    Task<IReadOnlyList<Document>> ListPendingReviewAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(Document document, CancellationToken ct = default);
}
