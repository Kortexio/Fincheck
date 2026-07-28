namespace Fincheck.Domain.ValueObjects;

public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.NewGuid());
    public static TenantId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct CompanyId(Guid Value)
{
    public static CompanyId New() => new(Guid.NewGuid());
    public static CompanyId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct AccountId(Guid Value)
{
    public static AccountId New() => new(Guid.NewGuid());
    public static AccountId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct MembershipId(Guid Value)
{
    public static MembershipId New() => new(Guid.NewGuid());
    public static MembershipId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct InvoiceId(Guid Value)
{
    public static InvoiceId New() => new(Guid.NewGuid());
    public static InvoiceId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct SupplierId(Guid Value)
{
    public static SupplierId New() => new(Guid.NewGuid());
    public static SupplierId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct BankAccountId(Guid Value)
{
    public static BankAccountId New() => new(Guid.NewGuid());
    public static BankAccountId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct BankTransactionId(Guid Value)
{
    public static BankTransactionId New() => new(Guid.NewGuid());
    public static BankTransactionId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct BankConnectionId(Guid Value)
{
    public static BankConnectionId New() => new(Guid.NewGuid());
    public static BankConnectionId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct DocumentId(Guid Value)
{
    public static DocumentId New() => new(Guid.NewGuid());
    public static DocumentId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct CategoryId(Guid Value)
{
    public static CategoryId New() => new(Guid.NewGuid());
    public static CategoryId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct RoleId(Guid Value)
{
    public static RoleId New() => new(Guid.NewGuid());
    public static RoleId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct AlertRuleId(Guid Value)
{
    public static AlertRuleId New() => new(Guid.NewGuid());
    public static AlertRuleId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct AlertId(Guid Value)
{
    public static AlertId New() => new(Guid.NewGuid());
    public static AlertId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct AiInsightId(Guid Value)
{
    public static AiInsightId New() => new(Guid.NewGuid());
    public static AiInsightId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct ExternalUserId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct CashFlowForecastId(Guid Value)
{
    public static CashFlowForecastId New() => new(Guid.NewGuid());
    public static CashFlowForecastId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct EmailIngestionLogId(Guid Value)
{
    public static EmailIngestionLogId New() => new(Guid.NewGuid());
    public static EmailIngestionLogId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct AccessAuditLogId(Guid Value)
{
    public static AccessAuditLogId New() => new(Guid.NewGuid());
    public static AccessAuditLogId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct CategorizationRuleId(Guid Value)
{
    public static CategorizationRuleId New() => new(Guid.NewGuid());
    public static CategorizationRuleId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct PushSubscriptionId(Guid Value)
{
    public static PushSubscriptionId New() => new(Guid.NewGuid());
    public static PushSubscriptionId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

public readonly record struct ApiKeyId(Guid Value)
{
    public static ApiKeyId New() => new(Guid.NewGuid());
    public static ApiKeyId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
