using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.DTOs;

public sealed record TenantDto(
    Guid Id,
    string Name,
    string SchemaName,
    SubscriptionPlan Plan,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record MembershipDto(
    Guid Id,
    string Email,
    string ExternalUserId,
    Guid RoleId,
    string RoleName,
    string Status);

public sealed record BankAccountDto(
    Guid Id,
    string Iban,
    string BankName,
    string Currency,
    decimal Balance,
    DateTimeOffset? LastSyncedAt);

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
    string? Color);

public sealed record InvoiceDto(
    Guid Id,
    Guid SupplierId,
    decimal Total,
    string Currency,
    DateOnly DueDate,
    InvoiceStatus Status);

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
    DateOnly PeriodEnd);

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
    decimal Forecast30Days,
    DateTimeOffset? ForecastGeneratedAt);

public sealed record InflowsOutflowsDto(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Inflows,
    decimal Outflows,
    decimal Net,
    string Currency);

public sealed record DashboardSummaryDto(
    decimal TotalBalance,
    string Currency,
    int RunwayDays,
    int PendingInvoices,
    int UnreadAlerts,
    int UncategorizedTransactions,
    decimal Forecast30Days);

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
