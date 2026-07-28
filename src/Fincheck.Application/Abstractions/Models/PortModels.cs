using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Models;

public sealed record IncomingEmail(
    string MessageId,
    string Subject,
    string From,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<EmailAttachment> Attachments,
    string? To = null);

public sealed record EmailAttachment(
    string FileName,
    string ContentType,
    byte[] Content);

public sealed record ExtractedLineItem(
    string Description,
    decimal Qty,
    decimal UnitPrice,
    decimal VatRate);

public sealed record ExtractedInvoice(
    string SupplierName,
    string? SupplierNif,
    decimal TotalAmount,
    Currency Currency,
    DateOnly DueDate,
    DateOnly? IssueDate,
    string? InvoiceNumber,
    decimal Confidence,
    IReadOnlyList<ExtractedLineItem>? LineItems = null);

public sealed record NormalizedInvoice(
    string SupplierName,
    Nif? SupplierNif,
    Money Total,
    DateOnly DueDate,
    DateOnly? IssueDate,
    string? InvoiceNumber,
    ConfidenceScore Confidence,
    IReadOnlyList<ExtractedLineItem>? LineItems = null);

public sealed record ExtractedBankStatementLine(
    DateOnly Date,
    string Description,
    decimal Amount,
    decimal? Balance = null,
    bool Suspect = false);

/// <summary>
/// Structured bank statement extraction. Header fields (IBAN, holder, NIF…) come from the
/// statement title block; <see cref="Lines"/> are the movements.
/// </summary>
public sealed record ExtractedBankStatement(
    string? AccountHint,
    string? BankName,
    string? CurrencyCode,
    decimal Confidence,
    IReadOnlyList<ExtractedBankStatementLine> Lines,
    string? Iban = null,
    string? AccountHolderName = null,
    string? HolderNif = null,
    string? AddressLine = null,
    string? City = null,
    string? PostalCode = null,
    string? Country = null,
    decimal? ClosingBalance = null,
    string? Swift = null,
    string? LineSource = null,
    decimal? BalanceContinuity = null,
    decimal? HeaderCompleteness = null,
    decimal? LineAgreement = null);

public sealed record FinancialBriefing(
    string Title,
    string Summary,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    IReadOnlyList<string> Highlights,
    decimal Confidence = 70m,
    string? FactsJson = null);

public sealed record AnomalyDetectionResult(
    BankTransactionId TransactionId,
    string Reason,
    decimal Confidence,
    string? Description = null,
    decimal? Amount = null,
    decimal? Average30d = null);

public sealed record ExpenseAnalysisResult(
    string Title,
    string Summary,
    IReadOnlyList<CategoryExpenseShare> TopCategories,
    decimal Confidence = 70m,
    string? FactsJson = null);

public sealed record WeeklyBriefingFacts(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Income,
    decimal Expenses,
    decimal Net,
    int TransactionCount,
    decimal TotalBalance,
    int PendingInvoiceCount,
    decimal PendingInvoiceTotal,
    IReadOnlyList<CategoryExpenseShare> TopExpenseCategories);

public sealed record AnomalyFactsItem(
    Guid TransactionId,
    string Description,
    decimal Amount,
    decimal Average30d,
    decimal Ratio,
    string Reason);

public sealed record AnomalyFacts(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal AverageOutflow30d,
    IReadOnlyList<AnomalyFactsItem> Items);

public sealed record ExpenseAnalysisFacts(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal TotalExpenses,
    IReadOnlyList<CategoryExpenseShare> TopCategories);

public sealed record CategoryExpenseShare(
    CategoryId? CategoryId,
    string CategoryName,
    decimal Amount,
    Currency Currency);

public sealed record CashFlowForecastResult(
    int HorizonDays,
    decimal ProjectedBalance,
    Currency Currency,
    decimal Confidence,
    string Narrative,
    decimal LowBound = 0,
    decimal HighBound = 0);

public sealed record ActionRecommendation(
    string Title,
    string Rationale,
    string Priority);

public sealed record InsolvencyRiskResult(
    int Score,
    string Level,
    string Summary,
    IReadOnlyList<string> Drivers);

public sealed record PeriodComparisonResult(
    string Title,
    string Summary,
    decimal CurrentNet,
    decimal PreviousNet,
    decimal ChangePercent,
    Currency Currency,
    IReadOnlyList<string> Highlights);

public sealed record SeasonalityResult(
    string Title,
    string Summary,
    IReadOnlyList<MonthlyOutflowAverage> MonthlyAverages,
    IReadOnlyList<int> PeakMonths);

public sealed record NegotiationSuggestionResult(
    SupplierId? SupplierId,
    string SupplierName,
    decimal TotalSpend,
    Currency Currency,
    string SuggestedTalkingPoints,
    decimal? EstimatedSavingsPercent,
    DateOnly PeriodStart,
    DateOnly PeriodEnd);

public sealed record MonthlyOutflowAverage(
    int Year,
    int Month,
    decimal AverageDailyOutflow,
    decimal TotalOutflow,
    Currency Currency);

public sealed record ReconciliationSuggestion(
    InvoiceId InvoiceId,
    BankTransactionId TransactionId,
    decimal Score,
    string Reason);

public sealed record RecurringPaymentDetection(
    string DescriptionPattern,
    decimal AverageAmount,
    Currency Currency,
    string Frequency,
    int OccurrenceCount);

public sealed record CategorySuggestion(
    CategoryId? CategoryId,
    string CategoryName,
    decimal Confidence);

public sealed record CheckoutSession(
    string SessionId,
    string CheckoutUrl,
    SubscriptionPlan Plan);

public sealed record SubscriptionStatusInfo(
    SubscriptionPlan Plan,
    SubscriptionStatus Status,
    DateTimeOffset? CurrentPeriodEnd);

public sealed record SyncedTransaction(
    string ExternalId,
    BankAccountId BankAccountId,
    decimal Amount,
    Currency Currency,
    string Description,
    DateTimeOffset BookedAt);

public sealed record SyncedAccount(
    string ExternalAccountId,
    string Iban,
    string BankName,
    Currency Currency,
    decimal Balance);

public sealed record BankConnectionSession(
    string SessionId,
    string AuthorizationUrl,
    string State);

public sealed record BankSyncResult(
    BankConnectionId ConnectionId,
    IReadOnlyList<SyncedAccount> Accounts,
    IReadOnlyList<SyncedTransaction> Transactions,
    string? ExternalSessionId = null,
    bool RequiresReauth = false);

public sealed record BankWebhookProcessResult(
    BankConnectionId? ConnectionId,
    TenantId? TenantId,
    int SyncedTransactionCount,
    string Message,
    bool Success = true,
    BankSyncResult? Sync = null);

public sealed record ReportFile(
    string FileName,
    string ContentType,
    byte[] Content);

public sealed record EmailMessage(
    string To,
    string Subject,
    string BodyHtml,
    string? BodyText = null);
