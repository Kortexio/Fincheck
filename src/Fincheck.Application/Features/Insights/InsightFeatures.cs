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

namespace Fincheck.Application.Features.Insights;

[RequirePermission(Permission.ViewInsights)]
public sealed record GenerateWeeklyBriefingCommand : IRequest<Result<Guid>>;

public sealed class GenerateWeeklyBriefingCommandHandler : IRequestHandler<GenerateWeeklyBriefingCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public GenerateWeeklyBriefingCommandHandler(
        IAiInsightGenerator ai,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _ai = ai;
        _insights = insights;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(GenerateWeeklyBriefingCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var briefing = await _ai.GenerateWeeklyBriefingAsync(_tenantContext.TenantId, cancellationToken);
        var body = briefing.Summary;
        if (briefing.Highlights.Count > 0)
            body += "\n\n" + string.Join("\n", briefing.Highlights.Select(h => $"• {h}"));

        var insight = AiInsight.Create(
            _tenantContext.TenantId,
            AiInsightType.WeeklyBriefing,
            briefing.Title,
            body,
            briefing.PeriodStart,
            briefing.PeriodEnd);

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}

[RequirePermission(Permission.ViewInsights)]
public sealed record ListInsightsQuery(AiInsightType? Type = null) : IRequest<Result<IReadOnlyList<InsightDto>>>;

public sealed class ListInsightsQueryHandler : IRequestHandler<ListInsightsQuery, Result<IReadOnlyList<InsightDto>>>
{
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;

    public ListInsightsQueryHandler(IAiInsightRepository insights, ITenantContext tenantContext)
    {
        _insights = insights;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<InsightDto>>> Handle(ListInsightsQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InsightDto>>(ApplicationErrors.Common.TenantRequired);

        var items = await _insights.ListAsync(_tenantContext.TenantId, request.Type, cancellationToken);
        var dtos = items.Select(i => new InsightDto(
            i.Id.Value,
            i.Type,
            i.Title,
            i.Body,
            i.GeneratedAt,
            i.PeriodStart,
            i.PeriodEnd)).ToList();

        return Result.Success<IReadOnlyList<InsightDto>>(dtos);
    }
}

[RequirePermission(Permission.ViewInsights)]
public sealed record DetectAnomaliesCommand : IRequest<Result<int>>;

public sealed class DetectAnomaliesCommandHandler : IRequestHandler<DetectAnomaliesCommand, Result<int>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IBankTransactionRepository _transactions;
    private readonly IAlertRepository _alerts;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public DetectAnomaliesCommandHandler(
        IAiInsightGenerator ai,
        IBankTransactionRepository transactions,
        IAlertRepository alerts,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _transactions = transactions;
        _alerts = alerts;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(DetectAnomaliesCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var anomalies = await _ai.DetectAnomaliesAsync(_tenantContext.TenantId, cancellationToken);
        var count = 0;

        foreach (var anomaly in anomalies)
        {
            var tx = await _transactions.GetByIdAsync(anomaly.TransactionId, _tenantContext.TenantId, cancellationToken);
            if (tx is null)
                continue;

            tx.MarkAnomaly();
            await _alerts.AddAsync(
                Alert.Create(
                    _tenantContext.TenantId,
                    AlertSeverity.Warning,
                    "Suspicious transaction",
                    anomaly.Reason),
                cancellationToken);

            count++;
        }

        if (count > 0)
        {
            await _insights.AddAsync(
                AiInsight.Create(
                    _tenantContext.TenantId,
                    AiInsightType.AnomalyDetection,
                    $"{count} anomalies detected",
                    $"Detected {count} anomalous transactions.",
                    _clock.Today.AddDays(-7),
                    _clock.Today),
                cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(count);
    }
}
