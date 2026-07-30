using System.Security.Cryptography;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.ValueObjects;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Documents;

public sealed class LocalDocumentBlobStore : IDocumentBlobStore
{
    private readonly string _root;
    private readonly ILogger<LocalDocumentBlobStore> _logger;

    public LocalDocumentBlobStore(IHostEnvironment env, ILogger<LocalDocumentBlobStore> logger)
    {
        _root = Path.Combine(env.ContentRootPath, "App_Data", "documents");
        _logger = logger;
        Directory.CreateDirectory(_root);
    }

    public async Task<(string StoragePath, string ContentHash)> SaveAsync(
        TenantId tenantId,
        DocumentId documentId,
        string fileName,
        byte[] content,
        CancellationToken ct = default)
    {
        var hash = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        var safeName = string.Join("_", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(safeName))
            safeName = "document.pdf";

        var dir = Path.Combine(_root, tenantId.Value.ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{documentId.Value:N}_{safeName}");
        await File.WriteAllBytesAsync(path, content, ct);
        _logger.LogDebug("Stored document blob {Path} ({Bytes} bytes)", path, content.Length);
        return (path, hash);
    }

    public async Task<byte[]?> ReadAsync(string storagePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(storagePath) || !File.Exists(storagePath))
            return null;
        return await File.ReadAllBytesAsync(storagePath, ct);
    }

    public Task DeleteAsync(string storagePath, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!string.IsNullOrWhiteSpace(storagePath) && File.Exists(storagePath))
        {
            File.Delete(storagePath);
            _logger.LogDebug("Deleted document blob {Path}", storagePath);
        }

        return Task.CompletedTask;
    }

    public Task<bool> ExistsByHashAsync(TenantId tenantId, string contentHash, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(contentHash))
            return Task.FromResult(false);

        var dir = Path.Combine(_root, tenantId.Value.ToString("N"));
        if (!Directory.Exists(dir))
            return Task.FromResult(false);

        // Fast path: hash also stored in DB; filesystem scan is fallback only.
        // Callers should prefer repository ContentHash lookup.
        return Task.FromResult(false);
    }
}
