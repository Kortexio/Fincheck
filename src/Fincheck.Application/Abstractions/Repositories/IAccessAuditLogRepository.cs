using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface IAccessAuditLogRepository
{
    Task AddAsync(AccessAuditLog log, CancellationToken ct = default);
}
