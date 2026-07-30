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
public sealed record GetDashboardSummaryQuery : IRequest<Result<DashboardSummaryDto>>;

public sealed class GetDashboardSummaryQueryHandler : IRequestHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly IInvoiceRepository _invoices;
    private readonly IAlertRepository _alerts;
    private readonly IBankTransactionRepository _transactions;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly ICompanyRepository _companies;
    private readonly ITenantRepository _tenants;
    private readonly IFxRateProvider _fx;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public GetDashboardSummaryQueryHandler(
        IBankAccountRepository accounts,
        IInvoiceRepository invoices,
        IAlertRepository alerts,
        IBankTransactionRepository transactions,
        ICashFlowForecastRepository forecasts,
        ICompanyRepository companies,
        ITenantRepository tenants,
        IFxRateProvider fx,
        ITenantContext tenantContext,
        IClock clock)
    {
        _accounts = accounts;
        _invoices = invoices;
        _alerts = alerts;
        _transactions = transactions;
        _forecasts = forecasts;
        _companies = companies;
        _tenants = tenants;
        _fx = fx;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task<Result<DashboardSummaryDto>> Handle(GetDashboardSummaryQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<DashboardSummaryDto>(ApplicationErrors.Common.TenantRequired);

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

        var company = await _companies.GetByTenantAsync(_tenantContext.TenantId, cancellationToken);
        CompanyProfileDto? companyDto = null;
        if (company is not null)
        {
            companyDto = new CompanyProfileDto(
                company.Name,
                company.LegalName,
                company.Nif?.Value,
                company.AddressLine,
                company.City,
                company.PostalCode,
                company.Country,
                company.Phone,
                company.ContactEmail,
                company.IsComplete,
                company.EntityType);
        }
        else
        {
            var tenant = await _tenants.GetByIdAsync(_tenantContext.TenantId, cancellationToken);
            if (tenant is not null)
            {
                companyDto = new CompanyProfileDto(
                    tenant.Name,
                    null, null, null, null, null, null, null, null,
                    IsComplete: false);
            }
        }

        return Result.Success(new DashboardSummaryDto(
            totalBalance,
            currency.ToString(),
            runwayDays,
            pending.Count,
            unread.Count,
            uncategorized.Count,
            forecast?.ProjectedBalance.Amount ?? totalBalance,
            convertedEur,
            hasMixed,
            companyDto));
    }
}
