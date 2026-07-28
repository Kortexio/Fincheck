using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Fincheck.Infrastructure.Persistence;

/// <summary>
/// Unified DbContext for Identity + domain tables.
/// MVP: single database with TenantId column filtering on tenant-scoped tables.
/// Full schema-per-tenant migrator is scaffolded via <see cref="TenantProvisioning"/> (Postgres CREATE SCHEMA);
/// production may later route tenant queries to dedicated schemas.
/// </summary>
public sealed class FincheckDbContext : IdentityDbContext<ApplicationUser>
{
    public FincheckDbContext(DbContextOptions<FincheckDbContext> options)
        : base(options)
    {
    }

    public DbSet<TenantEntity> Tenants => Set<TenantEntity>();
    public DbSet<CompanyEntity> Companies => Set<CompanyEntity>();
    public DbSet<MembershipEntity> Memberships => Set<MembershipEntity>();
    public new DbSet<RoleEntity> Roles => Set<RoleEntity>();
    public DbSet<RolePermissionEntity> RolePermissions => Set<RolePermissionEntity>();
    public DbSet<BankConnectionEntity> BankConnections => Set<BankConnectionEntity>();
    public DbSet<BankAccountEntity> BankAccounts => Set<BankAccountEntity>();
    public DbSet<BankTransactionEntity> BankTransactions => Set<BankTransactionEntity>();
    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();
    public DbSet<SupplierEntity> Suppliers => Set<SupplierEntity>();
    public DbSet<InvoiceEntity> Invoices => Set<InvoiceEntity>();
    public DbSet<DocumentEntity> Documents => Set<DocumentEntity>();
    public DbSet<AiInsightEntity> AiInsights => Set<AiInsightEntity>();
    public DbSet<AlertRuleEntity> AlertRules => Set<AlertRuleEntity>();
    public DbSet<AlertEntity> Alerts => Set<AlertEntity>();
    public DbSet<CashFlowForecastEntity> CashFlowForecasts => Set<CashFlowForecastEntity>();
    public DbSet<EmailIngestionLogEntity> EmailIngestionLogs => Set<EmailIngestionLogEntity>();
    public DbSet<AccessAuditLogEntity> AccessAuditLogs => Set<AccessAuditLogEntity>();
    public DbSet<ApiKeyEntity> ApiKeys => Set<ApiKeyEntity>();
    public DbSet<CategorizationRuleEntity> CategorizationRules => Set<CategorizationRuleEntity>();
    public DbSet<OutboxJobEntity> OutboxJobs => Set<OutboxJobEntity>();
    public DbSet<PushSubscriptionEntity> PushSubscriptions => Set<PushSubscriptionEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(FincheckDbContext).Assembly);

        // SQLite cannot ORDER BY / compare DateTimeOffset natively — store as UTC ticks (long).
        // PostgreSQL keeps native timestamptz (as in EF migrations).
        if (Database.IsSqlite())
        {
            var dtoToLong = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero));
            var dtoNullToLong = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.UtcTicks : null,
                v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);

            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.ClrType.GetProperties())
                {
                    if (property.PropertyType == typeof(DateTimeOffset))
                        builder.Entity(entityType.ClrType).Property(property.Name).HasConversion(dtoToLong);
                    else if (property.PropertyType == typeof(DateTimeOffset?))
                        builder.Entity(entityType.ClrType).Property(property.Name).HasConversion(dtoNullToLong);
                }
            }
        }
    }
}
