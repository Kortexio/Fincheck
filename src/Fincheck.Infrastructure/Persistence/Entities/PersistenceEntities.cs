namespace Fincheck.Infrastructure.Persistence.Entities;

public class TenantEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string SchemaName { get; set; } = string.Empty;
    public int Plan { get; set; }
    public int Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class CompanyEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public int EntityType { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? LegalName { get; set; }
    public string? Nif { get; set; }
    public string? AddressLine { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; }
    public string? Phone { get; set; }
    public string? ContactEmail { get; set; }
}

public class MembershipEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public Guid RoleId { get; set; }
    public int Status { get; set; }
}

public class RoleEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsSystem { get; set; }
    public List<RolePermissionEntity> Permissions { get; set; } = [];
}

public class RolePermissionEntity
{
    public Guid RoleId { get; set; }
    public int Permission { get; set; }
    public RoleEntity? Role { get; set; }
}

public class BankConnectionEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string? ExternalConnectionId { get; set; }
    public int Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
}

public class BankAccountEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BankConnectionId { get; set; }
    public string Iban { get; set; } = string.Empty;
    public string? Swift { get; set; }
    public string BankName { get; set; } = string.Empty;
    public int Currency { get; set; }
    public decimal BalanceAmount { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public string? ExternalAccountId { get; set; }
}

public class BankTransactionEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BankAccountId { get; set; }
    public decimal Amount { get; set; }
    public int Currency { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset BookedAt { get; set; }
    public Guid? CategoryId { get; set; }
    public bool IsCategorized { get; set; }
    public bool IsAnomaly { get; set; }
    public string? ExternalId { get; set; }
}

public class CategoryEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ParentId { get; set; }
    public string? Color { get; set; }
}

public class SupplierEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Nif { get; set; }
    public string? Iban { get; set; }
    public int AutoApproveAfterCount { get; set; }
    public int ApprovalCountWithoutCorrection { get; set; }
    public string? LegalName { get; set; }
    public string? Sector { get; set; }
    public string? Address { get; set; }
}

public class InvoiceEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SupplierId { get; set; }
    public decimal TotalAmount { get; set; }
    public int Currency { get; set; }
    public DateOnly DueDate { get; set; }
    public int Status { get; set; }
    public Guid? MatchedBankTransactionId { get; set; }
}

public class DocumentEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? InvoiceId { get; set; }
    public int Type { get; set; }
    public int Status { get; set; }
    public string? SourceEmailId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public decimal Confidence { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public string? ExtractionJson { get; set; }
    public string? StoragePath { get; set; }
    public string? ContentHash { get; set; }
}

public class AiInsightEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public int Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset GeneratedAt { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public decimal Confidence { get; set; } = 70m;
    public int Status { get; set; } = 1; // AiInsightStatus.Active
    public string? FactsJson { get; set; }
    public DateTimeOffset? DismissedAt { get; set; }
}

public class AlertRuleEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Type { get; set; }
    public decimal? Threshold { get; set; }
    public bool IsEnabled { get; set; }
}

public class AlertEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? RuleId { get; set; }
    public int Severity { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsRead { get; set; }
}

public class CashFlowForecastEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public int HorizonDays { get; set; }
    public decimal ProjectedBalanceAmount { get; set; }
    public int Currency { get; set; }
    public DateTimeOffset GeneratedAt { get; set; }
    public decimal Confidence { get; set; }
}

public class EmailIngestionLogEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string MessageId { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public int Status { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}

public class AccessAuditLogEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public int? Permission { get; set; }
    public string? PolicyVersionId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; }
}

public class ApiKeyEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public string KeyPrefix { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}

public class CategorizationRuleEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string MatchPattern { get; set; } = string.Empty;
    public Guid CategoryId { get; set; }
    public bool IsEnabled { get; set; }
    public int Priority { get; set; }
}

public class OutboxJobEntity
{
    public Guid Id { get; set; }
    public Guid? TenantId { get; set; }
    public string JobType { get; set; } = string.Empty;
    public string Payload { get; set; } = "{}";
    public int Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? Error { get; set; }
}

public class PushSubscriptionEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string UserExternalId { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
