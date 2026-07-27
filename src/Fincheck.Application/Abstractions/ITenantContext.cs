using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public interface ITenantContext
{
    TenantId TenantId { get; }
    string? SchemaName { get; }
    bool HasTenant { get; }
}
