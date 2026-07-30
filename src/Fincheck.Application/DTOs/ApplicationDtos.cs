using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.DTOs;

public sealed record TenantDto(
    Guid Id,
    string Name,
    string SchemaName,
    SubscriptionPlan Plan,
    string Status,
    DateTimeOffset CreatedAt,
    string? IngestionEmail = null,
    string? LegalName = null,
    string? Nif = null,
    string? AddressLine = null,
    string? City = null,
    string? PostalCode = null,
    string? Country = null,
    string? Phone = null,
    string? ContactEmail = null,
    EntityType EntityType = EntityType.Company);

public sealed record MembershipDto(
    Guid Id,
    string Email,
    string ExternalUserId,
    Guid RoleId,
    string RoleName,
    string Status);

public sealed record MyEntityDto(
    Guid TenantId,
    string Name,
    string RoleName,
    string Status,
    bool IsCurrent);

public sealed record BankAccountDto(
    Guid Id,
    string Iban,
    string BankName,
    string Currency,
    decimal Balance,
    DateTimeOffset? LastSyncedAt,
    string? Swift = null);

public sealed record BankTransactionDto(
    Guid Id,
    Guid BankAccountId,
    decimal Amount,
    string Currency,
    string Description,
    DateTimeOffset BookedAt,
    Guid? CategoryId,
    bool IsCategorized,
    bool IsAnomaly);

public sealed record CategoryDto(
    Guid Id,
    string Name,
    Guid? ParentId,
    string? Color,
    string? ParentName = null);

public sealed record CategorizationRuleDto(
    Guid Id,
    string Name,
    string MatchPattern,
    Guid CategoryId,
    string? CategoryName,
    bool IsEnabled,
    int Priority);

public sealed record InvoiceLineItemDto(
    string Description,
    decimal Qty,
    decimal UnitPrice,
    decimal VatRate);

public sealed record InvoiceDto(
    Guid Id,
    Guid SupplierId,
    decimal Total,
    string Currency,
    DateOnly DueDate,
    InvoiceStatus Status,
    string? SupplierName = null,
    string? InvoiceNumber = null,
    decimal? Confidence = null,
    Guid? MatchedBankTransactionId = null,
    IReadOnlyList<InvoiceLineItemDto>? LineItems = null,
    string? SupplierNif = null);

public sealed record BankConnectionDto(
    Guid Id,
    string Provider,
    string Status,
    string? ExternalConnectionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSyncedAt);

public sealed record AccessAuditLogDto(
    Guid Id,
    string Action,
    string Target,
    string Reason,
    string? Permission,
    DateTimeOffset OccurredAt);

public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    string KeyPrefix,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset? LastUsedAt,
    bool IsRevoked);

public sealed record SupplierDto(
    Guid Id,
    string Name,
    string? Nif,
    string? Iban,
    string? LegalName = null,
    string? Sector = null,
    string? Address = null);

public sealed record DocumentReviewDto(
    Guid DocumentId,
    Guid? InvoiceId,
    string FileName,
    string Status,
    decimal Confidence,
    DateTimeOffset ReceivedAt);

public sealed record InsightDto(
    Guid Id,
    AiInsightType Type,
    string Title,
    string Body,
    DateTimeOffset GeneratedAt,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Confidence = 70m,
    AiInsightStatus Status = AiInsightStatus.Active,
    string? FactsJson = null);

public sealed record AlertDto(
    Guid Id,
    AlertSeverity Severity,
    string Title,
    string Message,
    DateTimeOffset CreatedAt,
    bool IsRead);

public sealed record AlertRuleDto(
    Guid Id,
    string Name,
    AlertRuleType Type,
    decimal? Threshold,
    bool IsEnabled);

public sealed record CashFlowDashboardDto(
    decimal TotalBalance,
    string Currency,
    int RunwayDays,
    decimal CommitmentsNext7Days,
    decimal ForecastProjectedBalance,
    DateTimeOffset? ForecastGeneratedAt,
    int ForecastHorizonDays = 30,
    decimal ForecastConfidence = 0,
    decimal ForecastLowBound = 0,
    decimal ForecastHighBound = 0,
    int? InsolvencyRiskScore = null,
    string? InsolvencyRiskLevel = null,
    decimal? ConvertedTotalEur = null,
    bool HasMixedCurrencies = false);

public sealed record WhatIfSimulationDto(
    decimal MonthlyDelta,
    int HorizonDays,
    decimal BaselineProjectedBalance,
    decimal SimulatedProjectedBalance,
    decimal Difference,
    string Currency);

public sealed record ReconciliationSuggestionDto(
    Guid InvoiceId,
    Guid TransactionId,
    string InvoiceLabel,
    string TransactionLabel,
    decimal Score,
    string Reason);

public sealed record InflowsOutflowsDto(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Inflows,
    decimal Outflows,
    decimal Net,
    string Currency);

public sealed record CompanyProfileDto(
    string Name,
    string? LegalName,
    string? Nif,
    string? AddressLine,
    string? City,
    string? PostalCode,
    string? Country,
    string? Phone,
    string? ContactEmail,
    bool IsComplete,
    EntityType EntityType = EntityType.Company);

public sealed record DashboardSummaryDto(
    decimal TotalBalance,
    string Currency,
    int RunwayDays,
    int PendingInvoices,
    int UnreadAlerts,
    int UncategorizedTransactions,
    decimal Forecast30Days,
    decimal? ConvertedTotalEur = null,
    bool HasMixedCurrencies = false,
    CompanyProfileDto? Company = null);

public sealed record ExecutiveExpenseCategoryDto(string Name, decimal Amount);

public sealed record ExecutiveDashboardDto(
    decimal TotalBalance,
    string Currency,
    decimal? ConvertedTotalEur,
    int RunwayDays,
    decimal MonthlyBurn,
    decimal NetCashFlow30Days,
    decimal Inflows30Days,
    decimal Outflows30Days,
    decimal ForecastProjectedBalance,
    decimal PendingPayablesTotal,
    IReadOnlyList<ExecutiveExpenseCategoryDto> TopExpenseCategories,
    DateTimeOffset GeneratedAt);

public sealed record SyncHealthDto(
    int ActiveConnections,
    int ExpiredConnections,
    DateTimeOffset? LastSuccessfulSync,
    IReadOnlyList<BankAccountSyncStatusDto> Accounts);

public sealed record BankAccountSyncStatusDto(
    Guid AccountId,
    string BankName,
    DateTimeOffset? LastSyncedAt);

public sealed record CategorySuggestionDto(
    Guid TransactionId,
    Guid? CategoryId,
    string CategoryName,
    decimal Confidence);

public sealed record BankWebhookResultDto(int Synced, string Message);
