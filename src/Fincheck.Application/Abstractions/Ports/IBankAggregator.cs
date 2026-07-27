using Fincheck.Application.Abstractions.Models;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IBankAggregator
{
    Task<BankConnectionSession> StartConnectionAsync(
        TenantId tenantId,
        string provider,
        BankConnectionId connectionId,
        CancellationToken ct = default);

    Task<BankSyncResult> CompleteConnectionAsync(
        TenantId tenantId,
        string code,
        string state,
        CancellationToken ct = default);

    Task<BankSyncResult> SyncAsync(BankConnectionId connectionId, CancellationToken ct = default);

    Task<string> GetReconnectUrlAsync(BankConnectionId connectionId, CancellationToken ct = default);

    Task<BankWebhookProcessResult> ProcessWebhookAsync(
        string provider,
        string payload,
        IDictionary<string, string> headers,
        CancellationToken ct = default);
}
