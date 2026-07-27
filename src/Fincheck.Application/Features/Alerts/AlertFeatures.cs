using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Alerts;

[RequirePermission(Permission.ManageAlerts)]
public sealed record ListAlertsQuery(bool UnreadOnly = false) : IRequest<Result<IReadOnlyList<AlertDto>>>;

public sealed class ListAlertsQueryHandler : IRequestHandler<ListAlertsQuery, Result<IReadOnlyList<AlertDto>>>
{
    private readonly IAlertRepository _alerts;
    private readonly ITenantContext _tenantContext;

    public ListAlertsQueryHandler(IAlertRepository alerts, ITenantContext tenantContext)
    {
        _alerts = alerts;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<AlertDto>>> Handle(ListAlertsQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<AlertDto>>(ApplicationErrors.Common.TenantRequired);

        var alerts = await _alerts.ListAsync(
            _tenantContext.TenantId,
            request.UnreadOnly ? true : null,
            cancellationToken);

        var dtos = alerts.Select(a => new AlertDto(
            a.Id.Value,
            a.Severity,
            a.Title,
            a.Message,
            a.CreatedAt,
            a.IsRead)).ToList();

        return Result.Success<IReadOnlyList<AlertDto>>(dtos);
    }
}

[RequirePermission(Permission.ManageAlerts)]
public sealed record MarkAlertReadCommand(Guid AlertId) : IRequest<Result>;

public sealed class MarkAlertReadCommandHandler : IRequestHandler<MarkAlertReadCommand, Result>
{
    private readonly IAlertRepository _alerts;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public MarkAlertReadCommandHandler(
        IAlertRepository alerts,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _alerts = alerts;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(MarkAlertReadCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var alert = await _alerts.GetByIdAsync(AlertId.From(request.AlertId), _tenantContext.TenantId, cancellationToken);
        if (alert is null)
            return Result.Failure(ApplicationErrors.Alert.NotFound);

        alert.MarkRead();
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageAlerts)]
public sealed record UpsertAlertRuleCommand(
    Guid? RuleId,
    string Name,
    AlertRuleType Type,
    decimal? Threshold,
    bool IsEnabled = true) : IRequest<Result<Guid>>;

public sealed class UpsertAlertRuleCommandHandler : IRequestHandler<UpsertAlertRuleCommand, Result<Guid>>
{
    private readonly IAlertRuleRepository _rules;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UpsertAlertRuleCommandHandler(
        IAlertRuleRepository rules,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _rules = rules;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(UpsertAlertRuleCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        if (request.RuleId is not null)
        {
            var existing = await _rules.GetByIdAsync(
                AlertRuleId.From(request.RuleId.Value),
                _tenantContext.TenantId,
                cancellationToken);

            if (existing is null)
                return Result.Failure<Guid>(ApplicationErrors.AlertRule.NotFound);

            existing.Rename(request.Name);
            existing.UpdateThreshold(request.Threshold);
            if (request.IsEnabled) existing.Enable(); else existing.Disable();

            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Success(existing.Id.Value);
        }

        var created = AlertRule.Create(
            _tenantContext.TenantId,
            request.Name,
            request.Type,
            request.Threshold,
            request.IsEnabled);

        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        await _rules.AddAsync(created.Value, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(created.Value.Id.Value);
    }
}

[RequirePermission(Permission.ManageAlerts)]
public sealed record EvaluateAlertRulesCommand : IRequest<Result<int>>;

public sealed class EvaluateAlertRulesCommandHandler : IRequestHandler<EvaluateAlertRulesCommand, Result<int>>
{
    private readonly IAlertRuleRepository _rules;
    private readonly IAlertRepository _alerts;
    private readonly IBankAccountRepository _accounts;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public EvaluateAlertRulesCommandHandler(
        IAlertRuleRepository rules,
        IAlertRepository alerts,
        IBankAccountRepository accounts,
        ICashFlowForecastRepository forecasts,
        IInvoiceRepository invoices,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _rules = rules;
        _alerts = alerts;
        _accounts = accounts;
        _forecasts = forecasts;
        _invoices = invoices;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(EvaluateAlertRulesCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var rules = await _rules.ListEnabledAsync(_tenantContext.TenantId, cancellationToken);
        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var totalBalance = accounts.Sum(a => a.Balance.Amount);
        var forecast = await _forecasts.GetLatestAsync(_tenantContext.TenantId, cancellationToken);
        var created = 0;

        foreach (var rule in rules)
        {
            Alert? alert = rule.Type switch
            {
                AlertRuleType.BalanceBelow when rule.Threshold is not null && totalBalance < rule.Threshold =>
                    Alert.Create(_tenantContext.TenantId, AlertSeverity.Critical, rule.Name,
                        $"Balance {totalBalance:0.00} is below threshold {rule.Threshold:0.00}.", rule.Id),

                AlertRuleType.NegativeForecast when forecast is not null && forecast.ProjectedBalance.Amount < 0 =>
                    Alert.Create(_tenantContext.TenantId, AlertSeverity.Warning, rule.Name,
                        $"Forecast projects negative balance of {forecast.ProjectedBalance}.", rule.Id),

                AlertRuleType.InvoiceDueSoon => await CreateInvoiceDueAlertAsync(rule, cancellationToken),

                _ => null
            };

            if (alert is null)
                continue;

            await _alerts.AddAsync(alert, cancellationToken);
            created++;
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(created);
    }

    private async Task<Alert?> CreateInvoiceDueAlertAsync(AlertRule rule, CancellationToken ct)
    {
        var dueBefore = _clock.Today.AddDays(7);
        var dueSoon = await _invoices.ListAsync(_tenantContext.TenantId, InvoiceStatus.Approved, dueBefore, ct);
        if (dueSoon.Count == 0)
            return null;

        return Alert.Create(
            _tenantContext.TenantId,
            AlertSeverity.Info,
            rule.Name,
            $"{dueSoon.Count} invoice(s) due within 7 days.",
            rule.Id);
    }
}
