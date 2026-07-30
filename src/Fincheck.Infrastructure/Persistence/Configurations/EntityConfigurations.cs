using Fincheck.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fincheck.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<TenantEntity>
{
    public void Configure(EntityTypeBuilder<TenantEntity> b)
    {
        b.ToTable("Tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.SchemaName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.SchemaName).IsUnique();
    }
}

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<CompanyEntity>
{
    public void Configure(EntityTypeBuilder<CompanyEntity> b)
    {
        b.ToTable("Companies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.EntityType).IsRequired().HasDefaultValue(0);
        b.Property(x => x.LegalName).HasMaxLength(200);
        b.Property(x => x.Nif).HasMaxLength(20);
        b.Property(x => x.AddressLine).HasMaxLength(300);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.PostalCode).HasMaxLength(20);
        b.Property(x => x.Country).HasMaxLength(2);
        b.Property(x => x.Phone).HasMaxLength(40);
        b.Property(x => x.ContactEmail).HasMaxLength(320);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<MembershipEntity>
{
    public void Configure(EntityTypeBuilder<MembershipEntity> b)
    {
        b.ToTable("Memberships");
        b.HasKey(x => x.Id);
        b.Property(x => x.ExternalId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Email).HasMaxLength(320).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ExternalId }).IsUnique();
        // One-entity-per-email unique index is applied at runtime via
        // ITenantProvisioning.SyncMembershipOneEntityPerUserIndexAsync when Tenancy:AllowMultipleEntitiesPerUser=false.
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<RoleEntity>
{
    public void Configure(EntityTypeBuilder<RoleEntity> b)
    {
        b.ToTable("Roles");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasMany(x => x.Permissions)
            .WithOne(x => x.Role!)
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermissionEntity>
{
    public void Configure(EntityTypeBuilder<RolePermissionEntity> b)
    {
        b.ToTable("RolePermissions");
        b.HasKey(x => new { x.RoleId, x.Permission });
    }
}

internal sealed class BankConnectionConfiguration : IEntityTypeConfiguration<BankConnectionEntity>
{
    public void Configure(EntityTypeBuilder<BankConnectionEntity> b)
    {
        b.ToTable("BankConnections");
        b.HasKey(x => x.Id);
        b.Property(x => x.Provider).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccountEntity>
{
    public void Configure(EntityTypeBuilder<BankAccountEntity> b)
    {
        b.ToTable("BankAccounts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Iban).HasMaxLength(34).IsRequired();
        b.Property(x => x.Swift).HasMaxLength(11);
        b.Property(x => x.ExternalAccountId).HasMaxLength(200);
        b.Property(x => x.BankName).HasMaxLength(200).IsRequired();
        b.Property(x => x.BalanceAmount).HasPrecision(18, 2);
        b.HasIndex(x => x.TenantId);
        b.HasIndex(x => new { x.TenantId, x.ExternalAccountId });
    }
}

internal sealed class BankTransactionConfiguration : IEntityTypeConfiguration<BankTransactionEntity>
{
    public void Configure(EntityTypeBuilder<BankTransactionEntity> b)
    {
        b.ToTable("BankTransactions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.ExternalId).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.BookedAt });
        b.HasIndex(x => new { x.TenantId, x.BankAccountId });
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<CategoryEntity>
{
    public void Configure(EntityTypeBuilder<CategoryEntity> b)
    {
        b.ToTable("Categories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Color).HasMaxLength(32);
        b.HasIndex(x => new { x.TenantId, x.Name });
    }
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<SupplierEntity>
{
    public void Configure(EntityTypeBuilder<SupplierEntity> b)
    {
        b.ToTable("Suppliers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Nif).HasMaxLength(20);
        b.Property(x => x.Iban).HasMaxLength(34);
        b.Property(x => x.LegalName).HasMaxLength(300);
        b.Property(x => x.Sector).HasMaxLength(200);
        b.Property(x => x.Address).HasMaxLength(500);
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<InvoiceEntity>
{
    public void Configure(EntityTypeBuilder<InvoiceEntity> b)
    {
        b.ToTable("Invoices");
        b.HasKey(x => x.Id);
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.Status, x.DueDate });
    }
}

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<DocumentEntity>
{
    public void Configure(EntityTypeBuilder<DocumentEntity> b)
    {
        b.ToTable("Documents");
        b.HasKey(x => x.Id);
        b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.SourceEmailId).HasMaxLength(200);
        b.Property(x => x.StoragePath).HasMaxLength(500);
        b.Property(x => x.ContentHash).HasMaxLength(64);
        b.Property(x => x.Confidence).HasPrecision(5, 2);
        b.Property(x => x.ExtractionJson).HasColumnType("text");
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.ContentHash });
    }
}

internal sealed class AiInsightConfiguration : IEntityTypeConfiguration<AiInsightEntity>
{
    public void Configure(EntityTypeBuilder<AiInsightEntity> b)
    {
        b.ToTable("AiInsights");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Confidence).HasPrecision(5, 2);
        b.Property(x => x.FactsJson).HasColumnType("text");
        b.HasIndex(x => new { x.TenantId, x.Type, x.GeneratedAt });
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class AlertRuleConfiguration : IEntityTypeConfiguration<AlertRuleEntity>
{
    public void Configure(EntityTypeBuilder<AlertRuleEntity> b)
    {
        b.ToTable("AlertRules");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Threshold).HasPrecision(18, 2);
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class AlertConfiguration : IEntityTypeConfiguration<AlertEntity>
{
    public void Configure(EntityTypeBuilder<AlertEntity> b)
    {
        b.ToTable("Alerts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.IsRead, x.CreatedAt });
    }
}

internal sealed class CashFlowForecastConfiguration : IEntityTypeConfiguration<CashFlowForecastEntity>
{
    public void Configure(EntityTypeBuilder<CashFlowForecastEntity> b)
    {
        b.ToTable("CashFlowForecasts");
        b.HasKey(x => x.Id);
        b.Property(x => x.ProjectedBalanceAmount).HasPrecision(18, 2);
        b.Property(x => x.Confidence).HasPrecision(5, 2);
        b.HasIndex(x => new { x.TenantId, x.GeneratedAt });
    }
}

internal sealed class EmailIngestionLogConfiguration : IEntityTypeConfiguration<EmailIngestionLogEntity>
{
    public void Configure(EntityTypeBuilder<EmailIngestionLogEntity> b)
    {
        b.ToTable("EmailIngestionLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.MessageId).HasMaxLength(200).IsRequired();
        b.Property(x => x.Subject).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.MessageId }).IsUnique();
    }
}

internal sealed class AccessAuditLogConfiguration : IEntityTypeConfiguration<AccessAuditLogEntity>
{
    public void Configure(EntityTypeBuilder<AccessAuditLogEntity> b)
    {
        b.ToTable("AccessAuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.Target).HasMaxLength(200).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.PolicyVersionId).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.OccurredAt });
    }
}

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKeyEntity>
{
    public void Configure(EntityTypeBuilder<ApiKeyEntity> b)
    {
        b.ToTable("ApiKeys");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.KeyHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.KeyPrefix).HasMaxLength(16).IsRequired();
        b.HasIndex(x => x.KeyHash).IsUnique();
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class CategorizationRuleConfiguration : IEntityTypeConfiguration<CategorizationRuleEntity>
{
    public void Configure(EntityTypeBuilder<CategorizationRuleEntity> b)
    {
        b.ToTable("CategorizationRules");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.MatchPattern).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class OutboxJobConfiguration : IEntityTypeConfiguration<OutboxJobEntity>
{
    public void Configure(EntityTypeBuilder<OutboxJobEntity> b)
    {
        b.ToTable("OutboxJobs");
        b.HasKey(x => x.Id);
        b.Property(x => x.JobType).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.Status, x.CreatedAt });
    }
}

internal sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscriptionEntity>
{
    public void Configure(EntityTypeBuilder<PushSubscriptionEntity> b)
    {
        b.ToTable("PushSubscriptions");
        b.HasKey(x => x.Id);
        b.Property(x => x.UserExternalId).HasMaxLength(200).IsRequired();
        b.Property(x => x.Endpoint).HasMaxLength(2048).IsRequired();
        b.Property(x => x.P256dh).HasMaxLength(500).IsRequired();
        b.Property(x => x.Auth).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Endpoint }).IsUnique();
        b.HasIndex(x => x.TenantId);
    }
}
