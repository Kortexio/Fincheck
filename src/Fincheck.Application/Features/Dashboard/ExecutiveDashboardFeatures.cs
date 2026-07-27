using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Dashboard;

[RequirePermission(Permission.ViewDashboard)]
public sealed record GetExecutiveDashboardQuery : IRequest<Result<ExecutiveDashboardDto>>;

public sealed class GetExecutiveDashboardQueryHandler
    : IRequestHandler<GetExecutiveDashboardQuery, Result<ExecutiveDashboardDto>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IInvoiceRepository _invoices;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly ICategoryRepository _categories;
    private readonly IFxRateProvider _fx;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public GetExecutiveDashboardQueryHandler(
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IInvoiceRepository invoices,
        ICashFlowForecastRepository forecasts,
        ICategoryRepository categories,
        IFxRateProvider fx,
        ITenantContext tenantContext,
        IClock clock)
    {
        _accounts = accounts;
        _transactions = transactions;
        _invoices = invoices;
        _forecasts = forecasts;
        _categories = categories;
        _fx = fx;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task<Result<ExecutiveDashboardDto>> Handle(
        GetExecutiveDashboardQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ExecutiveDashboardDto>(ApplicationErrors.Common.TenantRequired);

        var tenantId = _tenantContext.TenantId;
        var today = _clock.Today;
        var accounts = await _accounts.ListByTenantAsync(tenantId, cancellationToken);
        var currency = accounts.FirstOrDefault()?.Currency ?? Currency.EUR;
        var totalBalance = accounts.Where(a => a.Currency == currency).Sum(a => a.Balance.Amount);

        decimal? convertedEur = null;
        var currencies = accounts.Select(a => a.Currency).Distinct().ToList();
        if (currencies.Count > 1 || currency != Currency.EUR)
        {
            decimal sumEur = 0;
            foreach (var account in accounts)
            {
                if (account.Currency == Currency.EUR)
                {
                    sumEur += account.Balance.Amount;
                    continue;
                }

                var rate = await _fx.GetRateAsync(account.Currency, Currency.EUR, today, cancellationToken);
                sumEur += account.Balance.Amount * rate;
            }

            convertedEur = sumEur;
        }
        else if (accounts.Count > 0)
        {
            convertedEur = totalBalance;
        }

        var from30 = today.AddDays(-30);
        var from90 = today.AddDays(-90);
        var recent90 = await _transactions.ListByPeriodAsync(tenantId, from90, today, cancellationToken);
        var recent30 = recent90
            .Where(t => DateOnly.FromDateTime(t.BookedAt.UtcDateTime) >= from30)
            .ToList();

        var outflows90 = recent90
            .Where(t => t.Amount.Currency == currency && t.Amount.Amount < 0)
            .Sum(t => Math.Abs(t.Amount.Amount));
        var dailyOutflow = outflows90 / 90m;
        var monthlyBurn = dailyOutflow * 30m;

        var runwayDays = dailyOutflow <= 0
            ? 365
            : (int)Math.Floor(Math.Max(totalBalance, 0) / dailyOutflow);

        var inflows30 = recent30
            .Where(t => t.Amount.Currency == currency && t.Amount.Amount > 0)
            .Sum(t => t.Amount.Amount);
        var outflows30 = recent30
            .Where(t => t.Amount.Currency == currency && t.Amount.Amount < 0)
            .Sum(t => Math.Abs(t.Amount.Amount));

        var forecast = await _forecasts.GetLatestAsync(tenantId, cancellationToken);
        var projected = forecast?.ProjectedBalance.Amount ?? totalBalance;

        var payables = await _invoices.GetAccountsPayableAsync(tenantId, cancellationToken);
        var pendingReview = await _invoices.GetPendingReviewAsync(tenantId, cancellationToken);
        var pendingPayables = payables
            .Concat(pendingReview)
            .Where(i => i.Total.Currency == currency)
            .Sum(i => i.Total.Amount);

        var categories = await _categories.ListByTenantAsync(tenantId, cancellationToken);
        var catNames = categories.ToDictionary(c => c.Id.Value, c => c.Name);
        var topExpenses = recent90
            .Where(t => t.Amount.Currency == currency && t.Amount.Amount < 0)
            .GroupBy(t => t.CategoryId?.Value)
            .Select(g => new ExecutiveExpenseCategoryDto(
                g.Key.HasValue && catNames.TryGetValue(g.Key.Value, out var name) ? name : "Sem categoria",
                g.Sum(x => Math.Abs(x.Amount.Amount))))
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();

        return Result.Success(new ExecutiveDashboardDto(
            totalBalance,
            currency.ToString(),
            convertedEur,
            runwayDays,
            monthlyBurn,
            inflows30 - outflows30,
            inflows30,
            outflows30,
            projected,
            pendingPayables,
            topExpenses,
            _clock.UtcNow));
    }
}
