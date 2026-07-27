using Fincheck.Domain.ValueObjects;

namespace Fincheck.Infrastructure.Tenancy;

public sealed class TenantSchemaResolver
{
    public string Resolve(TenantId tenantId, string schemaName) =>
        string.IsNullOrWhiteSpace(schemaName)
            ? $"tenant_{tenantId.Value:N}"
            : schemaName;
}
