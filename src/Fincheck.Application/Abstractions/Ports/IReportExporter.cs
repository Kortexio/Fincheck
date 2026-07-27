using Fincheck.Application.Abstractions.Models;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IReportExporter
{
    Task<ReportFile> ExportTransactionsCsvAsync(
        TenantId tenantId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<ReportFile> ExportCashFlowPdfAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default);

    Task<ReportFile> ExportCategoryStatementAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default);

    Task<ReportFile> ExportFixedCostsAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default);

    Task<ReportFile> ExportAccountantTocCsvAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default);

    /// <param name="format">"pdf" or "xlsx".</param>
    Task<ReportFile> ExportForecastAsync(
        TenantId tenantId,
        string format,
        int horizonMonths = 3,
        CancellationToken ct = default);

    Task<ReportFile> ExportExecutiveDashboardPdfAsync(
        TenantId tenantId,
        CancellationToken ct = default);
}
