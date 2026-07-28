using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class AiInsight : Entity
{
    private AiInsight(
        AiInsightId id,
        TenantId tenantId,
        AiInsightType type,
        string title,
        string body,
        DateTimeOffset generatedAt,
        DateOnly periodStart,
        DateOnly periodEnd,
        decimal confidence,
        AiInsightStatus status,
        string? factsJson,
        DateTimeOffset? dismissedAt)
    {
        Id = id;
        TenantId = tenantId;
        Type = type;
        Title = title;
        Body = body;
        GeneratedAt = generatedAt;
        PeriodStart = periodStart;
        PeriodEnd = periodEnd;
        Confidence = confidence;
        Status = status;
        FactsJson = factsJson;
        DismissedAt = dismissedAt;
    }

    public AiInsightId Id { get; }
    public TenantId TenantId { get; }
    public AiInsightType Type { get; }
    public string Title { get; }
    public string Body { get; }
    public DateTimeOffset GeneratedAt { get; }
    public DateOnly PeriodStart { get; }
    public DateOnly PeriodEnd { get; }
    public decimal Confidence { get; private set; }
    public AiInsightStatus Status { get; private set; }
    public string? FactsJson { get; private set; }
    public DateTimeOffset? DismissedAt { get; private set; }

    public static AiInsight Create(
        TenantId tenantId,
        AiInsightType type,
        string title,
        string body,
        DateOnly periodStart,
        DateOnly periodEnd,
        decimal confidence = 70m,
        string? factsJson = null)
    {
        var clamped = Math.Clamp(confidence, 0m, 100m);
        return new AiInsight(
            AiInsightId.New(),
            tenantId,
            type,
            title.Trim(),
            body.Trim(),
            DateTimeOffset.UtcNow,
            periodStart,
            periodEnd,
            clamped,
            AiInsightStatus.Active,
            string.IsNullOrWhiteSpace(factsJson) ? null : factsJson,
            dismissedAt: null);
    }

    public void Dismiss(DateTimeOffset? at = null)
    {
        if (Status == AiInsightStatus.Dismissed)
            return;
        Status = AiInsightStatus.Dismissed;
        DismissedAt = at ?? DateTimeOffset.UtcNow;
    }

    internal static AiInsight Rehydrate(
        AiInsightId id,
        TenantId tenantId,
        AiInsightType type,
        string title,
        string body,
        DateTimeOffset generatedAt,
        DateOnly periodStart,
        DateOnly periodEnd,
        decimal confidence = 70m,
        AiInsightStatus status = AiInsightStatus.Active,
        string? factsJson = null,
        DateTimeOffset? dismissedAt = null) =>
        new(id, tenantId, type, title, body, generatedAt, periodStart, periodEnd,
            Math.Clamp(confidence, 0m, 100m), status, factsJson, dismissedAt);
}
