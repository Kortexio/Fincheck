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
}
