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

[RequirePermission(Permission.ExportReports)]
public sealed record ExportFixedCostReportCommand(DateOnly PeriodStart, DateOnly PeriodEnd)
    : IRequest<Result<ReportFile>>;

public sealed class ExportFixedCostReportCommandHandler
    : IRequestHandler<ExportFixedCostReportCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportFixedCostReportCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(
        ExportFixedCostReportCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        var file = await _exporter.ExportFixedCostsAsync(
            _tenantContext.TenantId,
            request.PeriodStart,
            request.PeriodEnd,
            cancellationToken);

        return Result.Success(file);
    }
}

[RequirePermission(Permission.ExportReports)]
public sealed record ExportAccountantTocReportCommand(DateOnly PeriodStart, DateOnly PeriodEnd)
    : IRequest<Result<ReportFile>>;

public sealed class ExportAccountantTocReportCommandHandler
    : IRequestHandler<ExportAccountantTocReportCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportAccountantTocReportCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(
        ExportAccountantTocReportCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        var file = await _exporter.ExportAccountantTocCsvAsync(
            _tenantContext.TenantId,
            request.PeriodStart,
            request.PeriodEnd,
            cancellationToken);

        return Result.Success(file);
    }
}

[RequirePermission(Permission.ExportReports)]
public sealed record ExportForecastReportCommand(string Format = "pdf", int HorizonMonths = 3)
    : IRequest<Result<ReportFile>>;

public sealed class ExportForecastReportCommandHandler
    : IRequestHandler<ExportForecastReportCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportForecastReportCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(
        ExportForecastReportCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        var format = string.IsNullOrWhiteSpace(request.Format) ? "pdf" : request.Format.Trim().ToLowerInvariant();
        var file = await _exporter.ExportForecastAsync(
            _tenantContext.TenantId,
            format,
            request.HorizonMonths <= 0 ? 3 : request.HorizonMonths,
            cancellationToken);

        return Result.Success(file);
    }
}

[RequirePermission(Permission.ExportReports)]
public sealed record ExportExecutiveDashboardCommand : IRequest<Result<ReportFile>>;

public sealed class ExportExecutiveDashboardCommandHandler
    : IRequestHandler<ExportExecutiveDashboardCommand, Result<ReportFile>>
{
    private readonly IReportExporter _exporter;
    private readonly ITenantContext _tenantContext;

    public ExportExecutiveDashboardCommandHandler(IReportExporter exporter, ITenantContext tenantContext)
    {
        _exporter = exporter;
        _tenantContext = tenantContext;
    }

    public async Task<Result<ReportFile>> Handle(
        ExportExecutiveDashboardCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ReportFile>(ApplicationErrors.Common.TenantRequired);

        var file = await _exporter.ExportExecutiveDashboardPdfAsync(
            _tenantContext.TenantId,
            cancellationToken);

        return Result.Success(file);
    }
}
