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
}
