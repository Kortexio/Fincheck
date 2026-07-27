using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions;
using Fincheck.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Persistence;

public sealed partial class TenantProvisioning : ITenantProvisioning
{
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
        // MVP: shared schema with TenantId filtering. For Postgres, optionally CREATE SCHEMA as scaffold.
        var provider = _db.Database.ProviderName ?? string.Empty;
        if (provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            var safe = schemaName.Replace("\"", string.Empty, StringComparison.Ordinal);
            // Schema names are generated internally (alphanumeric slug); not user-supplied SQL.
#pragma warning disable EF1002
            await _db.Database.ExecuteSqlRawAsync($"CREATE SCHEMA IF NOT EXISTS \"{safe}\"", ct);
#pragma warning restore EF1002
            _logger.LogInformation("Provisioned Postgres schema {Schema} for tenant {TenantId}", safe, tenantId.Value);
        }
        else
        {
            await _db.Database.EnsureCreatedAsync(ct);
            _logger.LogInformation(
                "Sqlite/dev provisioning for tenant {TenantId} schema record {Schema} (shared tables)",
                tenantId.Value,
                schemaName);
        }
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex SchemaSlug();

    [GeneratedRegex(@"-+")]
    private static partial Regex MultiDash();
}
