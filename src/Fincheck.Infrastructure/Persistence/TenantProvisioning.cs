using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Persistence;

public sealed partial class TenantProvisioning : ITenantProvisioning
{
    private static readonly string[] BusinessTables =
    [
        "Companies",
        "BankConnections",
        "BankAccounts",
        "BankTransactions",
        "Categories",
        "Suppliers",
        "Invoices",
        "Documents",
        "AiInsights",
        "AlertRules",
        "Alerts",
        "CashFlowForecasts",
        "EmailIngestionLogs",
        "CategorizationRules",
        "OutboxJobs",
        "AccessAuditLogs"
    ];

    private readonly FincheckDbContext _db;
    private readonly ILogger<TenantProvisioning> _logger;

    public TenantProvisioning(FincheckDbContext db, ILogger<TenantProvisioning> logger)
    {
        _db = db;
        _logger = logger;
    }

    public string GenerateSchemaName(string companyName)
    {
        var slug = SchemaSlug().Replace(companyName.Trim().ToLowerInvariant(), "-");
        slug = MultiDash().Replace(slug, "-").Trim('-');
        if (string.IsNullOrWhiteSpace(slug))
            slug = "tenant";

        if (slug.Length > 40)
            slug = slug[..40].TrimEnd('-');

        var name = $"t_{slug}_{Guid.NewGuid():N}";
        return name.Length <= 63 ? name : name[..63];
    }

    public async Task ProvisionSchemaAsync(
        TenantId tenantId,
        string schemaName,
        CompanyProfileSeed? company = null,
        CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            var safe = SanitizeSchema(schemaName);
#pragma warning disable EF1002
            await _db.Database.ExecuteSqlRawAsync($"CREATE SCHEMA IF NOT EXISTS \"{safe}\"", ct);

            foreach (var table in BusinessTables)
            {
                var safeTable = SanitizeIdentifier(table);
                await _db.Database.ExecuteSqlRawAsync(
                    $"""
                     CREATE TABLE IF NOT EXISTS "{safe}"."{safeTable}"
                     (LIKE public."{safeTable}" INCLUDING ALL)
                     """,
                    ct);
            }
#pragma warning restore EF1002

            if (company is not null)
                await InsertCompanyIntoSchemaAsync(safe, tenantId, company, ct);

            _logger.LogInformation(
                "Provisioned Postgres schema {Schema} with {TableCount} business tables for tenant {TenantId}",
                safe,
                BusinessTables.Length,
                tenantId.Value);
        }
        else
        {
            await _db.Database.EnsureCreatedAsync(ct);
            _logger.LogInformation(
                "Sqlite/dev provisioning for tenant {TenantId} schema record {Schema} (shared tables; TenantId filtering)",
                tenantId.Value,
                schemaName);
        }
    }

    public async Task EnsureCompaniesInTenantSchemasAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

        var tenants = await _db.Tenants.AsNoTracking().ToListAsync(ct);
        foreach (var tenant in tenants)
        {
            var safe = SanitizeSchema(tenant.SchemaName);
#pragma warning disable EF1002
            await _db.Database.ExecuteSqlRawAsync(
                $"""
                 CREATE TABLE IF NOT EXISTS "{safe}"."Companies"
                 (LIKE public."Companies" INCLUDING ALL)
                 """,
                ct);
#pragma warning restore EF1002

            var count = await CountCompaniesInSchemaAsync(safe, tenant.Id, ct);
            if (count > 0)
                continue;

            var publicRow = await _db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantId == tenant.Id, ct);

            var seed = publicRow is null
                ? new CompanyProfileSeed(tenant.Name, Country: "PT")
                : new CompanyProfileSeed(
                    publicRow.Name,
                    publicRow.LegalName,
                    publicRow.Nif,
                    publicRow.AddressLine,
                    publicRow.City,
                    publicRow.PostalCode,
                    publicRow.Country,
                    publicRow.Phone,
                    publicRow.ContactEmail,
                    publicRow.Id,
                    publicRow.EntityType);

            await InsertCompanyIntoSchemaAsync(
                safe,
                TenantId.From(tenant.Id),
                seed,
                ct);
        }

        _logger.LogInformation("Ensured Companies table/row in {Count} tenant schemas", tenants.Count);
    }

    public async Task EnsureBankAccountSwiftColumnAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

#pragma warning disable EF1002
        await _db.Database.ExecuteSqlRawAsync(
            """ALTER TABLE public."BankAccounts" ADD COLUMN IF NOT EXISTS "Swift" character varying(11) NULL""",
            ct);

        var tenants = await _db.Tenants.AsNoTracking().ToListAsync(ct);
        foreach (var tenant in tenants)
        {
            var safe = SanitizeSchema(tenant.SchemaName);
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{safe}"."BankAccounts" ADD COLUMN IF NOT EXISTS "Swift" character varying(11) NULL""",
                ct);
        }
#pragma warning restore EF1002

        _logger.LogInformation("Ensured BankAccounts.Swift column in public + {Count} tenant schemas", tenants.Count);
    }

    public async Task EnsureAiInsightQualityColumnsAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

        async Task AlterAsync(string schema)
        {
#pragma warning disable EF1002
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."AiInsights" ADD COLUMN IF NOT EXISTS "Confidence" numeric(5,2) NOT NULL DEFAULT 70""",
                ct);
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."AiInsights" ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 1""",
                ct);
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."AiInsights" ADD COLUMN IF NOT EXISTS "FactsJson" text NULL""",
                ct);
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."AiInsights" ADD COLUMN IF NOT EXISTS "DismissedAt" timestamp with time zone NULL""",
                ct);
#pragma warning restore EF1002
        }

        await AlterAsync("public");
        var tenants = await _db.Tenants.AsNoTracking().ToListAsync(ct);
        foreach (var tenant in tenants)
            await AlterAsync(SanitizeSchema(tenant.SchemaName));

        _logger.LogInformation("Ensured AiInsights quality columns in public + {Count} tenant schemas", tenants.Count);
    }

    public async Task EnsureGenerateInsightsPermissionAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

        const int generateInsights = (int)Permission.GenerateInsights;
        // Owner has all via seed; Admin/Finance need GenerateInsights when upgrading existing DBs.
        await _db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "RolePermissions" ("RoleId", "Permission")
            SELECT r."Id", {0}
            FROM "Roles" r
            WHERE r."IsSystem" = TRUE
              AND r."Name" IN ('Owner', 'Admin', 'Finance')
              AND NOT EXISTS (
                SELECT 1 FROM "RolePermissions" rp
                WHERE rp."RoleId" = r."Id" AND rp."Permission" = {0})
            """,
            generateInsights);

        _logger.LogInformation("Ensured GenerateInsights permission on Owner/Admin/Finance system roles.");
    }

    public async Task EnsureBankAccountExternalAccountIdColumnAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

#pragma warning disable EF1002
        async Task AlterAsync(string schema)
        {
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."BankAccounts" ADD COLUMN IF NOT EXISTS "ExternalAccountId" character varying(200) NULL""",
                ct);
        }

        await AlterAsync("public");
        var tenants = await _db.Tenants.AsNoTracking().ToListAsync(ct);
        foreach (var tenant in tenants)
            await AlterAsync(SanitizeSchema(tenant.SchemaName));
#pragma warning restore EF1002

        _logger.LogInformation(
            "Ensured BankAccounts.ExternalAccountId in public + {Count} tenant schemas",
            tenants.Count);
    }

    public async Task EnsureDocumentStorageColumnsAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

#pragma warning disable EF1002
        async Task AlterAsync(string schema)
        {
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."Documents" ADD COLUMN IF NOT EXISTS "StoragePath" character varying(500) NULL""",
                ct);
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."Documents" ADD COLUMN IF NOT EXISTS "ContentHash" character varying(64) NULL""",
                ct);
        }

        await AlterAsync("public");
        var tenants = await _db.Tenants.AsNoTracking().ToListAsync(ct);
        foreach (var tenant in tenants)
            await AlterAsync(SanitizeSchema(tenant.SchemaName));
#pragma warning restore EF1002

        _logger.LogInformation(
            "Ensured Documents storage columns in public + {Count} tenant schemas",
            tenants.Count);
    }

    public async Task EnsureCompanyEntityTypeColumnAsync(CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

#pragma warning disable EF1002
        async Task AlterAsync(string schema)
        {
            await _db.Database.ExecuteSqlRawAsync(
                $"""ALTER TABLE "{schema}"."Companies" ADD COLUMN IF NOT EXISTS "EntityType" integer NOT NULL DEFAULT 0""",
                ct);
        }

        await AlterAsync("public");
        var tenants = await _db.Tenants.AsNoTracking().ToListAsync(ct);
        foreach (var tenant in tenants)
            await AlterAsync(SanitizeSchema(tenant.SchemaName));
#pragma warning restore EF1002

        _logger.LogInformation(
            "Ensured Companies.EntityType in public + {Count} tenant schemas",
            tenants.Count);
    }

    public async Task SyncMembershipOneEntityPerUserIndexAsync(
        bool allowMultipleEntitiesPerUser,
        CancellationToken ct = default)
    {
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return;

#pragma warning disable EF1002
        if (allowMultipleEntitiesPerUser)
        {
            await _db.Database.ExecuteSqlRawAsync(
                """DROP INDEX IF EXISTS public."IX_Memberships_Email_OneActiveEntity";""",
                ct);
            _logger.LogInformation(
                "Dropped IX_Memberships_Email_OneActiveEntity (Tenancy:AllowMultipleEntitiesPerUser=true).");
        }
        else
        {
            await _db.Database.ExecuteSqlRawAsync(
                """
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_Memberships_Email_OneActiveEntity"
                ON public."Memberships" ("Email")
                WHERE "Status" IN (1, 2)
                """,
                ct);
            _logger.LogInformation(
                "Ensured IX_Memberships_Email_OneActiveEntity (Tenancy:AllowMultipleEntitiesPerUser=false).");
        }
#pragma warning restore EF1002
    }

    private async Task<int> CountCompaniesInSchemaAsync(string schema, Guid tenantId, CancellationToken ct)
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await _db.Database.OpenConnectionAsync(ct);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"""SELECT COUNT(*) FROM "{schema}"."Companies" WHERE "TenantId" = @tid""";
        var p = cmd.CreateParameter();
        p.ParameterName = "tid";
        p.Value = tenantId;
        cmd.Parameters.Add(p);
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    private async Task InsertCompanyIntoSchemaAsync(
        string schema,
        TenantId tenantId,
        CompanyProfileSeed company,
        CancellationToken ct)
    {
        var id = company.Id ?? Guid.NewGuid();
        var sql =
            "INSERT INTO \"" + schema + "\".\"Companies\" " +
            "(\"Id\", \"TenantId\", \"Name\", \"LegalName\", \"Nif\", \"AddressLine\", \"City\", \"PostalCode\", \"Country\", \"Phone\", \"ContactEmail\", \"EntityType\") " +
            "SELECT {0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8}, {9}, {10}, {11} " +
            "WHERE NOT EXISTS (SELECT 1 FROM \"" + schema + "\".\"Companies\" c WHERE c.\"TenantId\" = {1})";
        await _db.Database.ExecuteSqlRawAsync(
            sql,
            id,
            tenantId.Value,
            company.Name,
            company.LegalName,
            company.Nif,
            company.AddressLine,
            company.City,
            company.PostalCode,
            string.IsNullOrWhiteSpace(company.Country) ? "PT" : company.Country!,
            company.Phone,
            company.ContactEmail,
            company.EntityType);
    }

    internal static string SanitizeSchema(string schemaName) =>
        schemaName.Replace("\"", string.Empty, StringComparison.Ordinal);

    private static string SanitizeIdentifier(string name)
    {
        if (!TableName().IsMatch(name))
            throw new ArgumentException($"Invalid table name: {name}", nameof(name));
        return name;
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex SchemaSlug();

    [GeneratedRegex(@"-+")]
    private static partial Regex MultiDash();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex TableName();
}
