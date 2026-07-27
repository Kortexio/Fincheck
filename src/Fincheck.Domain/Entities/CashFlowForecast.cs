using Fincheck.Domain.Common;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class CashFlowForecast : Entity
{
    private CashFlowForecast(
        CashFlowForecastId id,
        TenantId tenantId,
        int horizonDays,
        Money projectedBalance,
        DateTimeOffset generatedAt,
        ConfidenceScore confidence)
    {
        Id = id;
        TenantId = tenantId;
        HorizonDays = horizonDays;
        ProjectedBalance = projectedBalance;
        GeneratedAt = generatedAt;
        Confidence = confidence;
    }

    public CashFlowForecastId Id { get; }
    public TenantId TenantId { get; }
    public int HorizonDays { get; }
    public Money ProjectedBalance { get; }
    public DateTimeOffset GeneratedAt { get; }
    public ConfidenceScore Confidence { get; }

    public static CashFlowForecast Create(
        TenantId tenantId,
        int horizonDays,
        Money projectedBalance,
        ConfidenceScore confidence)
    {
        if (horizonDays <= 0)
            throw new ArgumentOutOfRangeException(nameof(horizonDays), "Horizon must be positive.");

        return new CashFlowForecast(
            CashFlowForecastId.New(),
            tenantId,
            horizonDays,
            projectedBalance,
            DateTimeOffset.UtcNow,
            confidence);
    }

    internal static CashFlowForecast Rehydrate(
        CashFlowForecastId id,
        TenantId tenantId,
        int horizonDays,
        Money projectedBalance,
        DateTimeOffset generatedAt,
        ConfidenceScore confidence) =>
        new(id, tenantId, horizonDays, projectedBalance, generatedAt, confidence);
}
