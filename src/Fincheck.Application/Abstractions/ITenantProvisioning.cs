using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public interface ITenantProvisioning
{
    Task ProvisionSchemaAsync(TenantId tenantId, string schemaName, CancellationToken ct = default);
    string GenerateSchemaName(string companyName);
}
