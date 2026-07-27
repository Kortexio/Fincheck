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
        DateOnly periodEnd)
    {
        Id = id;
        TenantId = tenantId;
        Type = type;
        Title = title;
        Body = body;
        GeneratedAt = generatedAt;
        PeriodStart = periodStart;
        PeriodEnd = periodEnd;
    }

    public AiInsightId Id { get; }
    public TenantId TenantId { get; }
    public AiInsightType Type { get; }
    public string Title { get; }
    public string Body { get; }
    public DateTimeOffset GeneratedAt { get; }
    public DateOnly PeriodStart { get; }
    public DateOnly PeriodEnd { get; }

    public static AiInsight Create(
        TenantId tenantId,
        AiInsightType type,
        string title,
        string body,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        return new AiInsight(
            AiInsightId.New(),
            tenantId,
            type,
            title.Trim(),
            body.Trim(),
            DateTimeOffset.UtcNow,
            periodStart,
            periodEnd);
    }

    internal static AiInsight Rehydrate(
        AiInsightId id,
        TenantId tenantId,
        AiInsightType type,
        string title,
        string body,
        DateTimeOffset generatedAt,
        DateOnly periodStart,
        DateOnly periodEnd) =>
        new(id, tenantId, type, title, body, generatedAt, periodStart, periodEnd);
}
