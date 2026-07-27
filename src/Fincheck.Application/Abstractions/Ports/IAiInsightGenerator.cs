using Fincheck.Application.Abstractions.Models;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IAiInsightGenerator
{
    Task<FinancialBriefing> GenerateWeeklyBriefingAsync(TenantId tenantId, CancellationToken ct = default);

    Task<IReadOnlyList<AnomalyDetectionResult>> DetectAnomaliesAsync(TenantId tenantId, CancellationToken ct = default);

    Task<ExpenseAnalysisResult> AnalyzeExpensesAsync(
        TenantId tenantId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default);

    Task<CashFlowForecastResult> ForecastCashFlowAsync(
        TenantId tenantId,
        int horizonDays,
        CancellationToken ct = default);

    Task<IReadOnlyList<RecurringPaymentDetection>> DetectRecurringPaymentsAsync(
        TenantId tenantId,
        CancellationToken ct = default);

    Task<IReadOnlyList<ActionRecommendation>> GenerateRecommendationsAsync(
        TenantId tenantId,
        CancellationToken ct = default);

    Task<InsolvencyRiskResult> AssessInsolvencyRiskAsync(
        TenantId tenantId,
        CancellationToken ct = default);

    Task<PeriodComparisonResult> ComparePeriodsAsync(
        TenantId tenantId,
        bool yearOverYear,
        CancellationToken ct = default);

    Task<SeasonalityResult> DetectSeasonalityAsync(
        TenantId tenantId,
        CancellationToken ct = default);

    Task<IReadOnlyList<NegotiationSuggestionResult>> SuggestNegotiationsAsync(
        TenantId tenantId,
        CancellationToken ct = default);
}
