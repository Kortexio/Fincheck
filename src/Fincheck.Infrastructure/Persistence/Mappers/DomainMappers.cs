using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Persistence.Entities;

namespace Fincheck.Infrastructure.Persistence.Mappers;

internal static class DomainMappers
{
    public static Tenant ToDomain(TenantEntity e) =>
        Tenant.Rehydrate(
            TenantId.From(e.Id),
            e.Name,
            e.SchemaName,
            (SubscriptionPlan)e.Plan,
            (TenantStatus)e.Status,
            e.CreatedAt);

    public static TenantEntity ToPersistence(Tenant d) => new()
    {
        Id = d.Id.Value,
        Name = d.Name,
        SchemaName = d.SchemaName,
        Plan = (int)d.Plan,
        Status = (int)d.Status,
        CreatedAt = d.CreatedAt
    };

    public static void Apply(Tenant d, TenantEntity e)
    {
        e.Name = d.Name;
        e.Plan = (int)d.Plan;
        e.Status = (int)d.Status;
    }

    public static Company ToDomain(CompanyEntity e) =>
        Company.Rehydrate(
            CompanyId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            e.LegalName,
            e.Nif is null ? null : Nif.Rehydrate(e.Nif),
            e.AddressLine,
            e.City,
            e.PostalCode,
            e.Country,
            e.Phone,
            e.ContactEmail,
            (EntityType)e.EntityType);

    public static CompanyEntity ToPersistence(Company d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        EntityType = (int)d.EntityType,
        Name = d.Name,
        LegalName = d.LegalName,
        Nif = d.Nif?.Value,
        AddressLine = d.AddressLine,
        City = d.City,
        PostalCode = d.PostalCode,
        Country = d.Country,
        Phone = d.Phone,
        ContactEmail = d.ContactEmail
    };

    public static void Apply(Company d, CompanyEntity e)
    {
        e.EntityType = (int)d.EntityType;
        e.Name = d.Name;
        e.LegalName = d.LegalName;
        e.Nif = d.Nif?.Value;
        e.AddressLine = d.AddressLine;
        e.City = d.City;
        e.PostalCode = d.PostalCode;
        e.Country = d.Country;
        e.Phone = d.Phone;
        e.ContactEmail = d.ContactEmail;
    }

    public static Membership ToDomain(MembershipEntity e) =>
        Membership.Rehydrate(
            MembershipId.From(e.Id),
            TenantId.From(e.TenantId),
            new ExternalUserId(e.ExternalId),
            Fincheck.Domain.ValueObjects.Email.Rehydrate(e.Email),
            RoleId.From(e.RoleId),
            (MembershipStatus)e.Status);

    public static MembershipEntity ToPersistence(Membership d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        ExternalId = d.ExternalId.Value,
        Email = d.Email.Value,
        RoleId = d.RoleId.Value,
        Status = (int)d.Status
    };

    public static void Apply(Membership d, MembershipEntity e)
    {
        e.Email = d.Email.Value;
        e.RoleId = d.RoleId.Value;
        e.Status = (int)d.Status;
    }

    public static Role ToDomain(RoleEntity e) =>
        Role.Rehydrate(
            RoleId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            e.IsSystem,
            e.Permissions.Select(p => (Permission)p.Permission));

    public static RoleEntity ToPersistence(Role d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Name = d.Name,
        IsSystem = d.IsSystem,
        Permissions = d.Permissions.Select(p => new RolePermissionEntity
        {
            RoleId = d.Id.Value,
            Permission = (int)p
        }).ToList()
    };

    public static void Apply(Role d, RoleEntity e)
    {
        e.Name = d.Name;
        e.Permissions.Clear();
        foreach (var p in d.Permissions)
        {
            e.Permissions.Add(new RolePermissionEntity
            {
                RoleId = d.Id.Value,
                Permission = (int)p
            });
        }
    }

    public static BankConnection ToDomain(BankConnectionEntity e) =>
        new(
            BankConnectionId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Provider,
            e.ExternalConnectionId,
            (BankConnectionStatus)e.Status,
            e.CreatedAt,
            e.LastSyncedAt);

    public static BankConnectionEntity ToPersistence(BankConnection d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Provider = d.Provider,
        ExternalConnectionId = d.ExternalConnectionId,
        Status = (int)d.Status,
        CreatedAt = d.CreatedAt,
        LastSyncedAt = d.LastSyncedAt
    };

    public static void Apply(BankConnection d, BankConnectionEntity e)
    {
        e.Provider = d.Provider;
        e.ExternalConnectionId = d.ExternalConnectionId;
        e.Status = (int)d.Status;
        e.LastSyncedAt = d.LastSyncedAt;
    }

    public static BankAccount ToDomain(BankAccountEntity e) =>
        BankAccount.Rehydrate(
            BankAccountId.From(e.Id),
            TenantId.From(e.TenantId),
            BankConnectionId.From(e.BankConnectionId),
            Iban.Rehydrate(e.Iban),
            e.BankName,
            (Currency)e.Currency,
            Money.FromSigned(e.BalanceAmount, (Currency)e.Currency),
            e.LastSyncedAt,
            SwiftCode.Rehydrate(e.Swift),
            e.ExternalAccountId);

    public static BankAccountEntity ToPersistence(BankAccount d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        BankConnectionId = d.BankConnectionId.Value,
        Iban = d.Iban.Value,
        Swift = d.Swift?.Value,
        BankName = d.BankName,
        Currency = (int)d.Currency,
        BalanceAmount = d.Balance.Amount,
        LastSyncedAt = d.LastSyncedAt,
        ExternalAccountId = d.ExternalAccountId
    };

    public static void Apply(BankAccount d, BankAccountEntity e)
    {
        e.Iban = d.Iban.Value;
        e.Swift = d.Swift?.Value;
        e.BankName = d.BankName;
        e.BalanceAmount = d.Balance.Amount;
        e.LastSyncedAt = d.LastSyncedAt;
        e.ExternalAccountId = d.ExternalAccountId;
    }

    public static BankTransaction ToDomain(BankTransactionEntity e) =>
        BankTransaction.Rehydrate(
            BankTransactionId.From(e.Id),
            TenantId.From(e.TenantId),
            BankAccountId.From(e.BankAccountId),
            Money.FromSigned(e.Amount, (Currency)e.Currency),
            e.Description,
            e.BookedAt,
            e.CategoryId.HasValue ? CategoryId.From(e.CategoryId.Value) : null,
            e.IsCategorized,
            e.IsAnomaly);

    public static BankTransactionEntity ToPersistence(BankTransaction d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        BankAccountId = d.BankAccountId.Value,
        Amount = d.Amount.Amount,
        Currency = (int)d.Amount.Currency,
        Description = d.Description,
        BookedAt = d.BookedAt,
        CategoryId = d.CategoryId?.Value,
        IsCategorized = d.IsCategorized,
        IsAnomaly = d.IsAnomaly
    };

    public static void Apply(BankTransaction d, BankTransactionEntity e)
    {
        e.Amount = d.Amount.Amount;
        e.Currency = (int)d.Amount.Currency;
        e.Description = d.Description;
        e.BookedAt = d.BookedAt;
        e.CategoryId = d.CategoryId?.Value;
        e.IsCategorized = d.IsCategorized;
        e.IsAnomaly = d.IsAnomaly;
    }

    public static Category ToDomain(CategoryEntity e) =>
        Category.Rehydrate(
            CategoryId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            e.ParentId.HasValue ? CategoryId.From(e.ParentId.Value) : null,
            e.Color);

    public static CategoryEntity ToPersistence(Category d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Name = d.Name,
        ParentId = d.ParentId?.Value,
        Color = d.Color
    };

    public static void Apply(Category d, CategoryEntity e)
    {
        e.Name = d.Name;
        e.ParentId = d.ParentId?.Value;
        e.Color = d.Color;
    }

    public static Supplier ToDomain(SupplierEntity e) =>
        Supplier.Rehydrate(
            SupplierId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            e.Nif is null ? null : Nif.Rehydrate(e.Nif),
            e.Iban is null ? null : Iban.Rehydrate(e.Iban),
            e.AutoApproveAfterCount,
            e.ApprovalCountWithoutCorrection,
            e.LegalName,
            e.Sector,
            e.Address);

    public static SupplierEntity ToPersistence(Supplier d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Name = d.Name,
        Nif = d.Nif?.Value,
        Iban = d.Iban?.Value,
        AutoApproveAfterCount = d.AutoApproveAfterCount,
        ApprovalCountWithoutCorrection = d.ApprovalCountWithoutCorrection,
        LegalName = d.LegalName,
        Sector = d.Sector,
        Address = d.Address
    };

    public static void Apply(Supplier d, SupplierEntity e)
    {
        e.Name = d.Name;
        e.Nif = d.Nif?.Value;
        e.Iban = d.Iban?.Value;
        e.AutoApproveAfterCount = d.AutoApproveAfterCount;
        e.ApprovalCountWithoutCorrection = d.ApprovalCountWithoutCorrection;
        e.LegalName = d.LegalName;
        e.Sector = d.Sector;
        e.Address = d.Address;
    }

    public static Invoice ToDomain(InvoiceEntity e) =>
        Invoice.Rehydrate(
            InvoiceId.From(e.Id),
            TenantId.From(e.TenantId),
            SupplierId.From(e.SupplierId),
            Money.FromSigned(e.TotalAmount, (Currency)e.Currency),
            e.DueDate,
            (InvoiceStatus)e.Status,
            e.MatchedBankTransactionId.HasValue
                ? BankTransactionId.From(e.MatchedBankTransactionId.Value)
                : null);

    public static InvoiceEntity ToPersistence(Invoice d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        SupplierId = d.SupplierId.Value,
        TotalAmount = d.Total.Amount,
        Currency = (int)d.Total.Currency,
        DueDate = d.DueDate,
        Status = (int)d.Status,
        MatchedBankTransactionId = d.MatchedBankTransactionId?.Value
    };

    public static void Apply(Invoice d, InvoiceEntity e)
    {
        e.SupplierId = d.SupplierId.Value;
        e.TotalAmount = d.Total.Amount;
        e.Currency = (int)d.Total.Currency;
        e.DueDate = d.DueDate;
        e.Status = (int)d.Status;
        e.MatchedBankTransactionId = d.MatchedBankTransactionId?.Value;
    }

    public static Document ToDomain(DocumentEntity e) =>
        Document.Rehydrate(
            DocumentId.From(e.Id),
            TenantId.From(e.TenantId),
            e.InvoiceId.HasValue ? InvoiceId.From(e.InvoiceId.Value) : null,
            (DocumentType)e.Type,
            (DocumentStatus)e.Status,
            e.SourceEmailId,
            e.FileName,
            ConfidenceScore.Rehydrate(e.Confidence),
            e.ReceivedAt,
            e.ExtractionJson,
            e.StoragePath,
            e.ContentHash);

    public static DocumentEntity ToPersistence(Document d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        InvoiceId = d.InvoiceId?.Value,
        Type = (int)d.Type,
        Status = (int)d.Status,
        SourceEmailId = d.SourceEmailId,
        FileName = d.FileName,
        Confidence = d.Confidence.Value,
        ReceivedAt = d.ReceivedAt,
        ExtractionJson = d.ExtractionJson,
        StoragePath = d.StoragePath,
        ContentHash = d.ContentHash
    };

    public static void Apply(Document d, DocumentEntity e)
    {
        e.InvoiceId = d.InvoiceId?.Value;
        e.Type = (int)d.Type;
        e.Status = (int)d.Status;
        e.Confidence = d.Confidence.Value;
        e.ExtractionJson = d.ExtractionJson;
        e.StoragePath = d.StoragePath;
        e.ContentHash = d.ContentHash;
    }

    public static AiInsight ToDomain(AiInsightEntity e) =>
        AiInsight.Rehydrate(
            AiInsightId.From(e.Id),
            TenantId.From(e.TenantId),
            (AiInsightType)e.Type,
            e.Title,
            e.Body,
            e.GeneratedAt,
            e.PeriodStart,
            e.PeriodEnd,
            e.Confidence,
            (AiInsightStatus)e.Status,
            e.FactsJson,
            e.DismissedAt);

    public static AiInsightEntity ToPersistence(AiInsight d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Type = (int)d.Type,
        Title = d.Title,
        Body = d.Body,
        GeneratedAt = d.GeneratedAt,
        PeriodStart = d.PeriodStart,
        PeriodEnd = d.PeriodEnd,
        Confidence = d.Confidence,
        Status = (int)d.Status,
        FactsJson = d.FactsJson,
        DismissedAt = d.DismissedAt
    };

    public static void Apply(AiInsight d, AiInsightEntity e)
    {
        e.Title = d.Title;
        e.Body = d.Body;
        e.Confidence = d.Confidence;
        e.Status = (int)d.Status;
        e.FactsJson = d.FactsJson;
        e.DismissedAt = d.DismissedAt;
    }

    public static AlertRule ToDomain(AlertRuleEntity e) =>
        AlertRule.Rehydrate(
            AlertRuleId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            (AlertRuleType)e.Type,
            e.Threshold,
            e.IsEnabled);

    public static AlertRuleEntity ToPersistence(AlertRule d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Name = d.Name,
        Type = (int)d.Type,
        Threshold = d.Threshold,
        IsEnabled = d.IsEnabled
    };

    public static void Apply(AlertRule d, AlertRuleEntity e)
    {
        e.Name = d.Name;
        e.Threshold = d.Threshold;
        e.IsEnabled = d.IsEnabled;
    }

    public static Alert ToDomain(AlertEntity e) =>
        Alert.Rehydrate(
            AlertId.From(e.Id),
            TenantId.From(e.TenantId),
            e.RuleId.HasValue ? AlertRuleId.From(e.RuleId.Value) : null,
            (AlertSeverity)e.Severity,
            e.Title,
            e.Message,
            e.CreatedAt,
            e.IsRead);

    public static AlertEntity ToPersistence(Alert d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        RuleId = d.RuleId?.Value,
        Severity = (int)d.Severity,
        Title = d.Title,
        Message = d.Message,
        CreatedAt = d.CreatedAt,
        IsRead = d.IsRead
    };

    public static void Apply(Alert d, AlertEntity e) => e.IsRead = d.IsRead;

    public static CashFlowForecast ToDomain(CashFlowForecastEntity e) =>
        CashFlowForecast.Rehydrate(
            CashFlowForecastId.From(e.Id),
            TenantId.From(e.TenantId),
            e.HorizonDays,
            Money.FromSigned(e.ProjectedBalanceAmount, (Currency)e.Currency),
            e.GeneratedAt,
            ConfidenceScore.Rehydrate(e.Confidence));

    public static CashFlowForecastEntity ToPersistence(CashFlowForecast d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        HorizonDays = d.HorizonDays,
        ProjectedBalanceAmount = d.ProjectedBalance.Amount,
        Currency = (int)d.ProjectedBalance.Currency,
        GeneratedAt = d.GeneratedAt,
        Confidence = d.Confidence.Value
    };

    public static EmailIngestionLog ToDomain(EmailIngestionLogEntity e) =>
        EmailIngestionLog.Rehydrate(
            EmailIngestionLogId.From(e.Id),
            TenantId.From(e.TenantId),
            e.MessageId,
            e.Subject,
            (EmailIngestionStatus)e.Status,
            e.Error,
            e.ProcessedAt);

    public static EmailIngestionLogEntity ToPersistence(EmailIngestionLog d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        MessageId = d.MessageId,
        Subject = d.Subject,
        Status = (int)d.Status,
        Error = d.Error,
        ProcessedAt = d.ProcessedAt
    };

    public static void Apply(EmailIngestionLog d, EmailIngestionLogEntity e)
    {
        e.Status = (int)d.Status;
        e.Error = d.Error;
        e.ProcessedAt = d.ProcessedAt;
    }

    public static AccessAuditLog ToDomain(AccessAuditLogEntity e) =>
        AccessAuditLog.Rehydrate(
            AccessAuditLogId.From(e.Id),
            TenantId.From(e.TenantId),
            MembershipId.From(e.ActorId),
            e.Action,
            e.Target,
            e.Permission.HasValue ? (Permission)e.Permission.Value : null,
            e.PolicyVersionId,
            e.Reason,
            e.OccurredAt);

    public static AccessAuditLogEntity ToPersistence(AccessAuditLog d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        ActorId = d.ActorId.Value,
        Action = d.Action,
        Target = d.Target,
        Permission = d.Permission.HasValue ? (int)d.Permission.Value : null,
        PolicyVersionId = d.PolicyVersionId,
        Reason = d.Reason,
        OccurredAt = d.OccurredAt
    };

    public static ApiKey ToDomain(ApiKeyEntity e) =>
        ApiKey.Rehydrate(
            ApiKeyId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            e.KeyHash,
            e.KeyPrefix,
            e.CreatedAt,
            e.RevokedAt,
            e.LastUsedAt);

    public static ApiKeyEntity ToPersistence(ApiKey d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Name = d.Name,
        KeyHash = d.KeyHash,
        KeyPrefix = d.KeyPrefix,
        CreatedAt = d.CreatedAt,
        RevokedAt = d.RevokedAt,
        LastUsedAt = d.LastUsedAt
    };

    public static void Apply(ApiKey d, ApiKeyEntity e)
    {
        e.Name = d.Name;
        e.RevokedAt = d.RevokedAt;
        e.LastUsedAt = d.LastUsedAt;
    }

    public static CategorizationRule ToDomain(CategorizationRuleEntity e) =>
        CategorizationRule.Rehydrate(
            CategorizationRuleId.From(e.Id),
            TenantId.From(e.TenantId),
            e.Name,
            e.MatchPattern,
            CategoryId.From(e.CategoryId),
            e.IsEnabled,
            e.Priority);

    public static CategorizationRuleEntity ToPersistence(CategorizationRule d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        Name = d.Name,
        MatchPattern = d.MatchPattern,
        CategoryId = d.CategoryId.Value,
        IsEnabled = d.IsEnabled,
        Priority = d.Priority
    };

    public static void Apply(CategorizationRule d, CategorizationRuleEntity e)
    {
        e.Name = d.Name;
        e.MatchPattern = d.MatchPattern;
        e.CategoryId = d.CategoryId.Value;
        e.IsEnabled = d.IsEnabled;
        e.Priority = d.Priority;
    }

    public static PushSubscription ToDomain(PushSubscriptionEntity e) =>
        PushSubscription.Rehydrate(
            PushSubscriptionId.From(e.Id),
            TenantId.From(e.TenantId),
            e.UserExternalId,
            e.Endpoint,
            e.P256dh,
            e.Auth,
            e.CreatedAt);

    public static PushSubscriptionEntity ToPersistence(PushSubscription d) => new()
    {
        Id = d.Id.Value,
        TenantId = d.TenantId.Value,
        UserExternalId = d.UserExternalId,
        Endpoint = d.Endpoint,
        P256dh = d.P256dh,
        Auth = d.Auth,
        CreatedAt = d.CreatedAt
    };

    public static void Apply(PushSubscription d, PushSubscriptionEntity e)
    {
        e.P256dh = d.P256dh;
        e.Auth = d.Auth;
    }
}
