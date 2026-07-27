using System.Data.Common;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions;
using Fincheck.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Persistence;

public sealed partial class TenantProvisioning : ITenantProvisioning
{
    private static readonly string[] BusinessTables =
    [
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

    public async Task ProvisionSchemaAsync(TenantId tenantId, string schemaName, CancellationToken ct = default)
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
