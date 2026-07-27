using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public interface ITenantContext
{
    TenantId TenantId { get; }
    bool HasTenant { get; }
}
