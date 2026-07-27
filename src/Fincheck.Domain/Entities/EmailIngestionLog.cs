using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class EmailIngestionLog : Entity
{
    private EmailIngestionLog(
        EmailIngestionLogId id,
        TenantId tenantId,
        string messageId,
        string subject,
        EmailIngestionStatus status,
        string? error,
        DateTimeOffset processedAt)
    {
        Id = id;
        TenantId = tenantId;
        MessageId = messageId;
        Subject = subject;
        Status = status;
        Error = error;
        ProcessedAt = processedAt;
    }

    public EmailIngestionLogId Id { get; }
    public TenantId TenantId { get; }
    public string MessageId { get; }
    public string Subject { get; }
    public EmailIngestionStatus Status { get; private set; }
    public string? Error { get; private set; }
    public DateTimeOffset ProcessedAt { get; private set; }

    public static EmailIngestionLog Create(
        TenantId tenantId,
        string messageId,
        string subject)
    {
        return new EmailIngestionLog(
            EmailIngestionLogId.New(),
            tenantId,
            messageId.Trim(),
            subject.Trim(),
            EmailIngestionStatus.Received,
            error: null,
            DateTimeOffset.UtcNow);
    }

    public void MarkProcessing() => Status = EmailIngestionStatus.Processing;

    public void MarkProcessed()
    {
        Status = EmailIngestionStatus.Processed;
        Error = null;
        ProcessedAt = DateTimeOffset.UtcNow;
    }

    public void MarkFailed(string error)
    {
        Status = EmailIngestionStatus.Failed;
        Error = error;
        ProcessedAt = DateTimeOffset.UtcNow;
    }

    public void MarkIgnored(string? reason = null)
    {
        Status = EmailIngestionStatus.Ignored;
        Error = reason;
        ProcessedAt = DateTimeOffset.UtcNow;
    }

    internal static EmailIngestionLog Rehydrate(
        EmailIngestionLogId id,
        TenantId tenantId,
        string messageId,
        string subject,
        EmailIngestionStatus status,
        string? error,
        DateTimeOffset processedAt) =>
        new(id, tenantId, messageId, subject, status, error, processedAt);
}
