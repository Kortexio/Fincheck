using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IEmailIngestionLogRepository
{
    Task<bool> ExistsByMessageIdAsync(TenantId tenantId, string messageId, CancellationToken ct = default);
    Task AddAsync(EmailIngestionLog log, CancellationToken ct = default);
}
