using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public interface IActionAuditWriter
{
    Task WriteAsync(
        string action,
        string target,
        string reason,
        Permission? permission = null,
        CancellationToken ct = default);
}
