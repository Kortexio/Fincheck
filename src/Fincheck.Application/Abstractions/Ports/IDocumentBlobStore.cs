using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IDocumentBlobStore
{
    Task<(string StoragePath, string ContentHash)> SaveAsync(
        TenantId tenantId,
        DocumentId documentId,
        string fileName,
        byte[] content,
        CancellationToken ct = default);

    Task<byte[]?> ReadAsync(string storagePath, CancellationToken ct = default);

    Task DeleteAsync(string storagePath, CancellationToken ct = default);

    Task<bool> ExistsByHashAsync(TenantId tenantId, string contentHash, CancellationToken ct = default);
}
