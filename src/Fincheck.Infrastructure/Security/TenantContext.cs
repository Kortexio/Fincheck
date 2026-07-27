using Fincheck.Application.Abstractions;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Infrastructure.Security;

/// <summary>
/// Request/circuit scoped tenant. Set by HTTP middleware (APIs) or BlazorTenantInitializer (UI).
/// </summary>
public sealed class TenantContext : ITenantContext
{
    public TenantId TenantId { get; private set; }
    public string? SchemaName { get; private set; }
    public bool HasTenant { get; private set; }

    public void SetTenant(TenantId tenantId, string? schemaName = null)
    {
        TenantId = tenantId;
        SchemaName = string.IsNullOrWhiteSpace(schemaName) ? null : schemaName.Trim();
        HasTenant = true;
    }

    public void Clear()
    {
        TenantId = default;
        SchemaName = null;
        HasTenant = false;
    }
}

public static class TenantResolutionHeader
{
    public const string Name = "X-Tenant-Id";
}
