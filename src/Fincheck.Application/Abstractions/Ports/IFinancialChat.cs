using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IFinancialChat
{
    Task<string> AskAsync(TenantId tenantId, string question, CancellationToken ct = default);
}
