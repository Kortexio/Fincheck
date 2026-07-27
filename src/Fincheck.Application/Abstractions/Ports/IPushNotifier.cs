using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IPushNotifier
{
    Task SendAsync(TenantId tenantId, string title, string body, CancellationToken ct = default);
}
