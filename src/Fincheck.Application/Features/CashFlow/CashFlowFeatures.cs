using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.CashFlow;

[RequirePermission(Permission.ViewCashFlow)]
public sealed record GetCashFlowDashboardQuery : IRequest<Result<CashFlowDashboardDto>>;

public sealed class GetCashFlowDashboardQueryHandler : IRequestHandler<GetCashFlowDashboardQuery, Result<CashFlowDashboardDto>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly IInvoiceRepository _invoices;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IAiInsightRepository _insights;
    private readonly IFxRateProvider _fx;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public GetCashFlowDashboardQueryHandler(
        IBankAccountRepository accounts,
        IInvoiceRepository invoices,
        ICashFlowForecastRepository forecasts,
        IBankTransactionRepository transactions,
        IAiInsightRepository insights,
        IFxRateProvider fx,
        ITenantContext tenantContext,
        IClock clock)
    {
        _accounts = accounts;
        _invoices = invoices;
        _forecasts = forecasts;
        _transactions = transactions;
        _insights = insights;
        _fx = fx;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task<Result<CashFlowDashboardDto>> Handle(GetCashFlowDashboardQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<CashFlowDashboardDto>(ApplicationErrors.Common.TenantRequired);

        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var currencies = accounts.Select(a => a.Currency).Distinct().ToList();
        var hasMixed = currencies.Count > 1;
        var currency = accounts.FirstOrDefault()?.Currency ?? Currency.EUR;
        var totalBalance = accounts.Where(a => a.Currency == currency).Sum(a => a.Balance.Amount);

        decimal? convertedEur = null;
        if (hasMixed || currency != Currency.EUR)
        {
            decimal sumEur = 0;
            foreach (var account in accounts)
            {
                if (account.Currency == Currency.EUR)
                {
                    sumEur += account.Balance.Amount;
                    continue;
                }

                var rate = await _fx.GetRateAsync(account.Currency, Currency.EUR, _clock.Today, cancellationToken);
                sumEur += account.Balance.Amount * rate;
            }

            convertedEur = sumEur;
        }
        else if (accounts.Count > 0)
        {
            convertedEur = totalBalance;
        }

        var dueBefore = _clock.Today.AddDays(7);
        var commitments = (await _invoices.ListAsync(_tenantContext.TenantId, InvoiceStatus.Approved, dueBefore, cancellationToken))
            .Where(i => i.Total.Currency == currency)
            .Sum(i => i.Total.Amount);

        var from = _clock.Today.AddDays(-30);
        var recent = await _transactions.ListByPeriodAsync(_tenantContext.TenantId, from, _clock.Today, cancellationToken);
        var dailyOutflow = recent
            .Where(t => t.Amount.Currency == currency && t.Amount.Amount < 0)
            .Sum(t => Math.Abs(t.Amount.Amount)) / 30m;

        var runwayDays = dailyOutflow <= 0
            ? 365
            : (int)Math.Floor(Math.Max(totalBalance, 0) / dailyOutflow);

        var forecast = await _forecasts.GetLatestAsync(_tenantContext.TenantId, cancellationToken);
        var projected = forecast?.ProjectedBalance.Amount ?? totalBalance;
        var confidence = forecast?.Confidence.Value ?? 0m;
        var spread = Math.Abs(projected - totalBalance) * Math.Max(0, (100m - confidence) / 100m);
        var low = projected - spread;
        var high = projected + spread;

        var riskInsight = (await _insights.ListAsync(
                _tenantContext.TenantId,
                AiInsightType.InsolvencyRisk,
                includeDismissed: false,
                cancellationToken))
            .OrderByDescending(i => i.GeneratedAt)
            .FirstOrDefault();
        int? riskScore = null;
        string? riskLevel = null;
        if (riskInsight is not null)
        {
            var match = System.Text.RegularExpressions.Regex.Match(riskInsight.Body, @"Score:\s*(\d+)");
            if (match.Success && int.TryParse(match.Groups[1].Value, out var s))
                riskScore = s;
            riskLevel = riskInsight.Title;
        }

        return Result.Success(new CashFlowDashboardDto(
            totalBalance,
            currency.ToString(),
            runwayDays,
            commitments,
            projected,
            forecast?.GeneratedAt,
            forecast?.HorizonDays ?? 30,
            confidence,
            low,
            high,
            riskScore,
            riskLevel,
            convertedEur,
            hasMixed));
    }
}

[RequirePermission(Permission.ViewCashFlow)]
public sealed record GenerateCashFlowForecastCommand(int HorizonDays = 30) : IRequest<Result<Guid>>;

public sealed class GenerateCashFlowForecastCommandHandler : IRequestHandler<GenerateCashFlowForecastCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public GenerateCashFlowForecastCommandHandler(
        IAiInsightGenerator ai,
        ICashFlowForecastRepository forecasts,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _ai = ai;
        _forecasts = forecasts;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(GenerateCashFlowForecastCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var horizon = request.HorizonDays is 60 or 90 ? request.HorizonDays : 30;
        var result = await _ai.ForecastCashFlowAsync(_tenantContext.TenantId, horizon, cancellationToken);
        var confValue = result.Confidence <= 1m ? result.Confidence * 100m : result.Confidence;
        var confidence = ConfidenceScore.Create(Math.Clamp(confValue, 0, 100));
        if (confidence.IsFailure)
            return Result.Failure<Guid>(confidence.Error);

        var forecast = CashFlowForecast.Create(
            _tenantContext.TenantId,
            result.HorizonDays,
            Money.FromSigned(result.ProjectedBalance, result.Currency),
            confidence.Value);

        await _forecasts.AddAsync(forecast, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(forecast.Id.Value);
    }
}

[RequirePermission(Permission.ViewCashFlow)]
public sealed record GetInflowsOutflowsQuery(DateOnly PeriodStart, DateOnly PeriodEnd)
    : IRequest<Result<InflowsOutflowsDto>>;

public sealed class GetInflowsOutflowsQueryHandler : IRequestHandler<GetInflowsOutflowsQuery, Result<InflowsOutflowsDto>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;

    public GetInflowsOutflowsQueryHandler(IBankTransactionRepository transactions, ITenantContext tenantContext)
    {
        _transactions = transactions;
        _tenantContext = tenantContext;
    }

    public async Task<Result<InflowsOutflowsDto>> Handle(GetInflowsOutflowsQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<InflowsOutflowsDto>(ApplicationErrors.Common.TenantRequired);

        var txs = await _transactions.ListByPeriodAsync(
            _tenantContext.TenantId,
            request.PeriodStart,
            request.PeriodEnd,
            cancellationToken);

        var currency = txs.FirstOrDefault()?.Amount.Currency ?? Currency.EUR;
        var inflows = txs.Where(t => t.Amount.Currency == currency && t.Amount.Amount > 0).Sum(t => t.Amount.Amount);
        var outflows = txs.Where(t => t.Amount.Currency == currency && t.Amount.Amount < 0).Sum(t => Math.Abs(t.Amount.Amount));

        return Result.Success(new InflowsOutflowsDto(
            request.PeriodStart,
            request.PeriodEnd,
            inflows,
            outflows,
            inflows - outflows,
            currency.ToString()));
    }
}

[RequirePermission(Permission.ViewCashFlow)]
public sealed record SimulateWhatIfQuery(decimal MonthlyDelta, int HorizonDays = 30)
    : IRequest<Result<WhatIfSimulationDto>>;

public sealed class SimulateWhatIfQueryHandler : IRequestHandler<SimulateWhatIfQuery, Result<WhatIfSimulationDto>>
{
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;

    public SimulateWhatIfQueryHandler(
        ICashFlowForecastRepository forecasts,
        IBankAccountRepository accounts,
        ITenantContext tenantContext)
    {
        _forecasts = forecasts;
        _accounts = accounts;
        _tenantContext = tenantContext;
    }

    public async Task<Result<WhatIfSimulationDto>> Handle(SimulateWhatIfQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<WhatIfSimulationDto>(ApplicationErrors.Common.TenantRequired);

        var horizon = request.HorizonDays <= 0 ? 30 : request.HorizonDays;
        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var currency = accounts.FirstOrDefault()?.Currency ?? Currency.EUR;
        var balance = accounts.Where(a => a.Currency == currency).Sum(a => a.Balance.Amount);

        var forecast = await _forecasts.GetLatestAsync(_tenantContext.TenantId, cancellationToken);
        var baseline = forecast?.ProjectedBalance.Amount ?? balance;
        var months = horizon / 30m;
        var simulated = baseline + request.MonthlyDelta * months;

        return Result.Success(new WhatIfSimulationDto(
            request.MonthlyDelta,
            horizon,
            baseline,
            simulated,
            simulated - baseline,
            currency.ToString()));
    }
}
