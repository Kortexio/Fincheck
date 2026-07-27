using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class Alert : Entity
{
    private Alert(
        AlertId id,
        TenantId tenantId,
        AlertRuleId? ruleId,
        AlertSeverity severity,
        string title,
        string message,
        DateTimeOffset createdAt,
        bool isRead)
    {
        Id = id;
        TenantId = tenantId;
        RuleId = ruleId;
        Severity = severity;
        Title = title;
        Message = message;
        CreatedAt = createdAt;
        IsRead = isRead;
    }

    public AlertId Id { get; }
    public TenantId TenantId { get; }
    public AlertRuleId? RuleId { get; }
    public AlertSeverity Severity { get; }
    public string Title { get; }
    public string Message { get; }
    public DateTimeOffset CreatedAt { get; }
    public bool IsRead { get; private set; }

    public static Alert Create(
        TenantId tenantId,
        AlertSeverity severity,
        string title,
        string message,
        AlertRuleId? ruleId = null)
    {
        return new Alert(
            AlertId.New(),
            tenantId,
            ruleId,
            severity,
            title.Trim(),
            message.Trim(),
            DateTimeOffset.UtcNow,
            isRead: false);
    }

    public void MarkRead() => IsRead = true;

    internal static Alert Rehydrate(
        AlertId id,
        TenantId tenantId,
        AlertRuleId? ruleId,
        AlertSeverity severity,
        string title,
        string message,
        DateTimeOffset createdAt,
        bool isRead) =>
        new(id, tenantId, ruleId, severity, title, message, createdAt, isRead);
}
