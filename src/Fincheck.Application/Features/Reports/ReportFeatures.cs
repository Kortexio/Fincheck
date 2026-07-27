using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Reports;

[RequirePermission(Permission.ExportReports)]
public sealed record ExportTransactionsCommand(
    string Format,
    DateOnly? From = null,
    DateOnly? To = null) : IRequest<Result<ReportFile>>;

public sealed class ExportTransactionsCommandHandler : IRequestHandler<ExportTransactionsCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportTransactionsCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(ExportTransactionsCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        // CSV is the MVP format; xlsx adapters can reuse the same port later.
        var file = await _exporter.ExportTransactionsCsvAsync(
            _tenantContext.TenantId,
            request.From,
            request.To,
            cancellationToken);

        return Result.Success(file);
    }
}

[RequirePermission(Permission.ExportReports)]
public sealed record ExportMonthlyCashFlowReportCommand(DateOnly PeriodStart, DateOnly PeriodEnd)
    : IRequest<Result<ReportFile>>;

public sealed class ExportMonthlyCashFlowReportCommandHandler
    : IRequestHandler<ExportMonthlyCashFlowReportCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportMonthlyCashFlowReportCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(
        ExportMonthlyCashFlowReportCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        var file = await _exporter.ExportCashFlowPdfAsync(
            _tenantContext.TenantId,
            request.PeriodStart,
            request.PeriodEnd,
            cancellationToken);

        return Result.Success(file);
    }
}

[RequirePermission(Permission.ExportReports)]
public sealed record ExportCategoryStatementCommand(DateOnly PeriodStart, DateOnly PeriodEnd)
    : IRequest<Result<ReportFile>>;

public sealed class ExportCategoryStatementCommandHandler
    : IRequestHandler<ExportCategoryStatementCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportCategoryStatementCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(
        ExportCategoryStatementCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        var file = await _exporter.ExportCategoryStatementAsync(
            _tenantContext.TenantId,
            request.PeriodStart,
            request.PeriodEnd,
            cancellationToken);

        return Result.Success(file);
    }
}
