using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Models;

public sealed record IncomingEmail(
    string MessageId,
    string Subject,
    string From,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<EmailAttachment> Attachments);

public sealed record EmailAttachment(
    string FileName,
    string ContentType,
    byte[] Content);

public sealed record ExtractedInvoice(
    string SupplierName,
    string? SupplierNif,
    decimal TotalAmount,
    Currency Currency,
    DateOnly DueDate,
    DateOnly? IssueDate,
    string? InvoiceNumber,
    decimal Confidence);

public sealed record NormalizedInvoice(
    string SupplierName,
    Nif? SupplierNif,
    Money Total,
    DateOnly DueDate,
    DateOnly? IssueDate,
    string? InvoiceNumber,
    ConfidenceScore Confidence);

public sealed record FinancialBriefing(
    string Title,
    string Summary,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    IReadOnlyList<string> Highlights);

public sealed record AnomalyDetectionResult(
    BankTransactionId TransactionId,
    string Reason,
    decimal Confidence);

public sealed record ExpenseAnalysisResult(
    string Title,
    string Summary,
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
    string Narrative);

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
    IReadOnlyList<SyncedTransaction> Transactions);

public sealed record ReportFile(
    string FileName,
    string ContentType,
    byte[] Content);

public sealed record EmailMessage(
    string To,
    string Subject,
    string BodyHtml,
    string? BodyText = null);
