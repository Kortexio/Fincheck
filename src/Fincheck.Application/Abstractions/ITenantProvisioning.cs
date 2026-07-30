using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public sealed record CompanyProfileSeed(
    string Name,
    string? LegalName = null,
    string? Nif = null,
    string? AddressLine = null,
    string? City = null,
    string? PostalCode = null,
    string? Country = null,
    string? Phone = null,
    string? ContactEmail = null,
    Guid? Id = null,
    int EntityType = 0);

public interface ITenantProvisioning
{
    Task ProvisionSchemaAsync(
        TenantId tenantId,
        string schemaName,
        CompanyProfileSeed? company = null,
        CancellationToken ct = default);

    string GenerateSchemaName(string companyName);

    /// <summary>Ensures each Postgres tenant schema has Companies table + row (backfill after migrations).</summary>
    Task EnsureCompaniesInTenantSchemasAsync(CancellationToken ct = default);

    /// <summary>Adds BankAccounts.Swift to public + tenant schemas when missing.</summary>
    Task EnsureBankAccountSwiftColumnAsync(CancellationToken ct = default);

    /// <summary>Adds AiInsights quality columns (Confidence/Status/FactsJson/DismissedAt) when missing.</summary>
    Task EnsureAiInsightQualityColumnsAsync(CancellationToken ct = default);

    /// <summary>Grants GenerateInsights to Owner/Admin/Finance system roles when missing.</summary>
    Task EnsureGenerateInsightsPermissionAsync(CancellationToken ct = default);

    /// <summary>Adds BankAccounts.ExternalAccountId to public + tenant schemas when missing.</summary>
    Task EnsureBankAccountExternalAccountIdColumnAsync(CancellationToken ct = default);

    /// <summary>Adds Documents storage columns (StoragePath/ContentHash) when missing.</summary>
    Task EnsureDocumentStorageColumnsAsync(CancellationToken ct = default);

    /// <summary>Adds Companies.EntityType to public + tenant schemas when missing.</summary>
    Task EnsureCompanyEntityTypeColumnAsync(CancellationToken ct = default);

    /// <summary>
    /// Syncs the one-entity-per-email unique index with <c>Tenancy:AllowMultipleEntitiesPerUser</c>.
    /// Creates the index when multi-entity is disabled; drops it when enabled.
    /// </summary>
    Task SyncMembershipOneEntityPerUserIndexAsync(bool allowMultipleEntitiesPerUser, CancellationToken ct = default);
}
