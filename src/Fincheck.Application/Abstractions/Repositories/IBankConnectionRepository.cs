using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public sealed class BankConnection
{
    public BankConnection(
        BankConnectionId id,
        TenantId tenantId,
        string provider,
        string? externalConnectionId,
        BankConnectionStatus status,
        DateTimeOffset createdAt,
        DateTimeOffset? lastSyncedAt)
    {
        Id = id;
        TenantId = tenantId;
        Provider = provider;
        ExternalConnectionId = externalConnectionId;
        Status = status;
        CreatedAt = createdAt;
        LastSyncedAt = lastSyncedAt;
    }

    public BankConnectionId Id { get; }
    public TenantId TenantId { get; }
    public string Provider { get; private set; }
    public string? ExternalConnectionId { get; private set; }
    public BankConnectionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LastSyncedAt { get; private set; }

    public static BankConnection CreatePending(TenantId tenantId, string provider) =>
        new(BankConnectionId.New(), tenantId, provider.Trim(), null, BankConnectionStatus.Pending, DateTimeOffset.UtcNow, null);

    public void MarkConnected(string externalConnectionId)
    {
        ExternalConnectionId = externalConnectionId;
        Status = BankConnectionStatus.Connected;
    }

    public void MarkExpired() => Status = BankConnectionStatus.Expired;

    public void MarkRequiresReauth() => Status = BankConnectionStatus.RequiresReauth;

    public void MarkRevoked() => Status = BankConnectionStatus.Revoked;

    public void MarkSynced(DateTimeOffset at) => LastSyncedAt = at;

    public void SetExternalConnectionId(string externalConnectionId) =>
        ExternalConnectionId = string.IsNullOrWhiteSpace(externalConnectionId)
            ? ExternalConnectionId
            : externalConnectionId.Trim();
}

public interface IBankConnectionRepository
{
    Task<BankConnection?> GetByIdAsync(BankConnectionId id, TenantId tenantId, CancellationToken ct = default);
    Task<BankConnection?> FindByIdAsync(BankConnectionId id, CancellationToken ct = default);
    Task<BankConnection?> FindByExternalConnectionIdAsync(string externalConnectionId, CancellationToken ct = default);
    Task<IReadOnlyList<BankConnection>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(BankConnection connection, CancellationToken ct = default);
}
