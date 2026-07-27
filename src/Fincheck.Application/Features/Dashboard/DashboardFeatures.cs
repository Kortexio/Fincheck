using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Dashboard;

[RequirePermission(Permission.ViewDashboard)]
public sealed record GetDashboardSummaryQuery : IRequest<Result<DashboardSummaryDto>>;

public sealed class GetDashboardSummaryQueryHandler : IRequestHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly IInvoiceRepository _invoices;
    private readonly IAlertRepository _alerts;
    private readonly IBankTransactionRepository _transactions;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public GetDashboardSummaryQueryHandler(
        IBankAccountRepository accounts,
        IInvoiceRepository invoices,
        IAlertRepository alerts,
        IBankTransactionRepository transactions,
        ICashFlowForecastRepository forecasts,
        ITenantContext tenantContext,
        IClock clock)
    {
        _accounts = accounts;
        _invoices = invoices;
        _alerts = alerts;
        _transactions = transactions;
        _forecasts = forecasts;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task<Result<DashboardSummaryDto>> Handle(GetDashboardSummaryQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<DashboardSummaryDto>(ApplicationErrors.Common.TenantRequired);

        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var currency = accounts.FirstOrDefault()?.Currency ?? Currency.EUR;
        var totalBalance = accounts.Where(a => a.Currency == currency).Sum(a => a.Balance.Amount);

        var pending = await _invoices.GetPendingReviewAsync(_tenantContext.TenantId, cancellationToken);
        var unread = await _alerts.ListAsync(_tenantContext.TenantId, unreadOnly: true, cancellationToken);
        var uncategorized = await _transactions.ListUncategorizedAsync(_tenantContext.TenantId, take: 500, cancellationToken);
        var forecast = await _forecasts.GetLatestAsync(_tenantContext.TenantId, cancellationToken);

        var from = _clock.Today.AddDays(-30);
        var recent = await _transactions.ListByPeriodAsync(_tenantContext.TenantId, from, _clock.Today, cancellationToken);
        var dailyOutflow = recent
            .Where(t => t.Amount.Currency == currency && t.Amount.Amount < 0)
            .Sum(t => Math.Abs(t.Amount.Amount)) / 30m;

        var runwayDays = dailyOutflow <= 0
            ? 365
            : (int)Math.Floor(Math.Max(totalBalance, 0) / dailyOutflow);

        return Result.Success(new DashboardSummaryDto(
            totalBalance,
            currency.ToString(),
            runwayDays,
            pending.Count,
            unread.Count,
            uncategorized.Count,
            forecast?.ProjectedBalance.Amount ?? totalBalance));
    }
}
