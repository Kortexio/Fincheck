using Fincheck.Application.Models;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IFinancialChat
{
    Task<FinancialChatReply> AskAsync(
        TenantId tenantId,
        string question,
        string? sessionId = null,
        string? userId = null,
        CancellationToken ct = default);
}
