using System.Text.Json;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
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

[RequirePermission(Permission.GenerateInsights)]
public sealed record GenerateWeeklyBriefingCommand : IRequest<Result<Guid>>;

/// <summary>Background job entry — no interactive user; tenant must already be set on ITenantContext.</summary>
public sealed record SystemGenerateWeeklyBriefingCommand : IRequest<Result<Guid>>;

public sealed class GenerateWeeklyBriefingCommandHandler
    : IRequestHandler<GenerateWeeklyBriefingCommand, Result<Guid>>,
      IRequestHandler<SystemGenerateWeeklyBriefingCommand, Result<Guid>>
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

    public Task<Result<Guid>> Handle(GenerateWeeklyBriefingCommand request, CancellationToken cancellationToken) =>
        CreateBriefingAsync(cancellationToken);

    public Task<Result<Guid>> Handle(SystemGenerateWeeklyBriefingCommand request, CancellationToken cancellationToken) =>
        CreateBriefingAsync(cancellationToken);

    private async Task<Result<Guid>> CreateBriefingAsync(CancellationToken cancellationToken)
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
            briefing.PeriodEnd,
            briefing.Confidence,
            briefing.FactsJson);

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}

[RequirePermission(Permission.ViewInsights)]
public sealed record ListInsightsQuery(
    AiInsightType? Type = null,
    bool IncludeDismissed = false) : IRequest<Result<IReadOnlyList<InsightDto>>>;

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

        var items = await _insights.ListAsync(
            _tenantContext.TenantId,
            request.Type,
            request.IncludeDismissed,
            cancellationToken);
        var dtos = items.Select(ToDto).ToList();
        return Result.Success<IReadOnlyList<InsightDto>>(dtos);
    }

    internal static InsightDto ToDto(AiInsight i) => new(
        i.Id.Value,
        i.Type,
        i.Title,
        i.Body,
        i.GeneratedAt,
        i.PeriodStart,
        i.PeriodEnd,
        i.Confidence,
        i.Status,
        i.FactsJson);
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record DismissInsightCommand(Guid InsightId) : IRequest<Result>;

public sealed class DismissInsightCommandHandler : IRequestHandler<DismissInsightCommand, Result>
{
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public DismissInsightCommandHandler(
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IUnitOfWork uow,
        IClock clock)
    {
        _insights = insights;
        _tenantContext = tenantContext;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result> Handle(DismissInsightCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var insight = await _insights.GetByIdAsync(
            AiInsightId.From(request.InsightId),
            _tenantContext.TenantId,
            cancellationToken);
        if (insight is null)
            return Result.Failure(Error.NotFound("Insight.NotFound", "Insight não encontrado."));

        insight.Dismiss(_clock.UtcNow);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record DetectAnomaliesCommand : IRequest<Result<int>>;

public sealed class DetectAnomaliesCommandHandler : IRequestHandler<DetectAnomaliesCommand, Result<int>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IBankTransactionRepository _transactions;
    private readonly IAlertRepository _alerts;
    private readonly IAiInsightRepository _insights;
    private readonly IInsightNarrator _narrator;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public DetectAnomaliesCommandHandler(
        IAiInsightGenerator ai,
        IBankTransactionRepository transactions,
        IAlertRepository alerts,
        IAiInsightRepository insights,
        IInsightNarrator narrator,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _transactions = transactions;
        _alerts = alerts;
        _insights = insights;
        _narrator = narrator;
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
        var factsItems = new List<AnomalyFactsItem>();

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
                    "Transação suspeita",
                    anomaly.Reason),
                cancellationToken);

            factsItems.Add(new AnomalyFactsItem(
                anomaly.TransactionId.Value,
                anomaly.Description ?? tx.Description,
                anomaly.Amount ?? Math.Abs(tx.Amount.Amount),
                anomaly.Average30d ?? 0m,
                anomaly.Average30d is > 0
                    ? (anomaly.Amount ?? Math.Abs(tx.Amount.Amount)) / anomaly.Average30d.Value
                    : 0m,
                anomaly.Reason));
            count++;
        }

        if (count > 0)
        {
            var end = _clock.Today;
            var start = end.AddDays(-30);
            var facts = new AnomalyFacts(
                start,
                end,
                factsItems.FirstOrDefault()?.Average30d ?? 0m,
                factsItems);
            var factsJson = JsonSerializer.Serialize(facts);
            var fallbackTitle = $"{count} anomalia(s) detetada(s)";
            var fallbackBody = string.Join(
                "\n",
                factsItems.Select(i => $"• {i.Description}: {i.Amount:0.00} EUR ({i.Reason})"));
            var narrative = await _narrator.NarrateAsync(
                AiInsightType.AnomalyDetection,
                factsJson,
                fallbackTitle,
                fallbackBody,
                cancellationToken);

            await _insights.AddAsync(
                AiInsight.Create(
                    _tenantContext.TenantId,
                    AiInsightType.AnomalyDetection,
                    narrative?.Title ?? fallbackTitle,
                    narrative?.Body ?? fallbackBody,
                    start,
                    end,
                    narrative?.Confidence ?? 82m,
                    factsJson),
                cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(count);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record AnalyzeExpensesCommand(DateOnly? From = null, DateOnly? To = null) : IRequest<Result<Guid>>;

public sealed class AnalyzeExpensesCommandHandler : IRequestHandler<AnalyzeExpensesCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public AnalyzeExpensesCommandHandler(
        IAiInsightGenerator ai,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(AnalyzeExpensesCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var to = request.To ?? _clock.Today;
        var from = request.From ?? to.AddDays(-30);
        var analysis = await _ai.AnalyzeExpensesAsync(_tenantContext.TenantId, from, to, cancellationToken);

        var body = analysis.Summary;
        if (analysis.TopCategories.Count > 0)
        {
            body += "\n\n" + string.Join(
                "\n",
                analysis.TopCategories.Select(c =>
                    $"• {c.CategoryName}: {c.Amount:0.00} {c.Currency}"));
        }

        var insight = AiInsight.Create(
            _tenantContext.TenantId,
            AiInsightType.ExpenseAnalysis,
            analysis.Title,
            body,
            from,
            to,
            analysis.Confidence,
            analysis.FactsJson);

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record DetectRecurringPaymentsCommand : IRequest<Result<int>>;

public sealed class DetectRecurringPaymentsCommandHandler : IRequestHandler<DetectRecurringPaymentsCommand, Result<int>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public DetectRecurringPaymentsCommandHandler(
        IAiInsightGenerator ai,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(DetectRecurringPaymentsCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var recurring = await _ai.DetectRecurringPaymentsAsync(_tenantContext.TenantId, cancellationToken);
        if (recurring.Count == 0)
            return Result.Success(0);

        var body = string.Join(
            "\n",
            recurring.Select(r =>
                $"• {r.DescriptionPattern}: avg {r.AverageAmount:0.00} {r.Currency}, {r.Frequency} ({r.OccurrenceCount}x)"));

        await _insights.AddAsync(
            AiInsight.Create(
                _tenantContext.TenantId,
                AiInsightType.RecurringPayment,
                $"{recurring.Count} pagamento(s) recorrente(s)",
                body,
                _clock.Today.AddDays(-90),
                _clock.Today),
            cancellationToken);

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(recurring.Count);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record GenerateRecommendationsCommand : IRequest<Result<Guid>>;

public sealed class GenerateRecommendationsCommandHandler : IRequestHandler<GenerateRecommendationsCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public GenerateRecommendationsCommandHandler(
        IAiInsightGenerator ai,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(GenerateRecommendationsCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var items = await _ai.GenerateRecommendationsAsync(_tenantContext.TenantId, cancellationToken);
        var body = string.Join("\n", items.Select(r => $"• [{r.Priority}] {r.Title}: {r.Rationale}"));
        var insight = AiInsight.Create(
            _tenantContext.TenantId,
            AiInsightType.Recommendation,
            $"{items.Count} recomendação(ões)",
            body,
            _clock.Today.AddDays(-30),
            _clock.Today);

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record AssessInsolvencyRiskCommand : IRequest<Result<Guid>>;

public sealed class AssessInsolvencyRiskCommandHandler : IRequestHandler<AssessInsolvencyRiskCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public AssessInsolvencyRiskCommandHandler(
        IAiInsightGenerator ai,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(AssessInsolvencyRiskCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var risk = await _ai.AssessInsolvencyRiskAsync(_tenantContext.TenantId, cancellationToken);
        var body = $"Score: {risk.Score}\n{risk.Summary}\n\n" +
                   string.Join("\n", risk.Drivers.Select(d => $"• {d}"));

        var insight = AiInsight.Create(
            _tenantContext.TenantId,
            AiInsightType.InsolvencyRisk,
            $"Risco de insolvência: {risk.Level}",
            body,
            _clock.Today.AddDays(-30),
            _clock.Today,
            Math.Clamp(risk.Score, 0, 100));

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record GenerateNegotiationSuggestionsCommand : IRequest<Result<int>>;

public sealed class GenerateNegotiationSuggestionsCommandHandler
    : IRequestHandler<GenerateNegotiationSuggestionsCommand, Result<int>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public GenerateNegotiationSuggestionsCommandHandler(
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

    public async Task<Result<int>> Handle(
        GenerateNegotiationSuggestionsCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var suggestions = await _ai.SuggestNegotiationsAsync(_tenantContext.TenantId, cancellationToken);
        if (suggestions.Count == 0)
            return Result.Success(0);

        foreach (var s in suggestions)
        {
            var savings = s.EstimatedSavingsPercent is { } pct
                ? $"\nPoupança estimada: ~{pct:0.#}%."
                : string.Empty;
            var body =
                $"Gastaste {s.TotalSpend:0.00} {s.Currency} com {s.SupplierName} " +
                $"({s.PeriodStart:d} – {s.PeriodEnd:d}).\n\n" +
                s.SuggestedTalkingPoints +
                savings;

            await _insights.AddAsync(
                AiInsight.Create(
                    _tenantContext.TenantId,
                    AiInsightType.NegotiationSuggestion,
                    $"Negociação sugerida — {s.SupplierName}",
                    body,
                    s.PeriodStart,
                    s.PeriodEnd),
                cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(suggestions.Count);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record ComparePeriodsCommand(bool YearOverYear = false) : IRequest<Result<Guid>>;

public sealed class ComparePeriodsCommandHandler : IRequestHandler<ComparePeriodsCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public ComparePeriodsCommandHandler(
        IAiInsightGenerator ai,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _ai = ai;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(ComparePeriodsCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var cmp = await _ai.ComparePeriodsAsync(_tenantContext.TenantId, request.YearOverYear, cancellationToken);
        var body = cmp.Summary + "\n\n" + string.Join("\n", cmp.Highlights.Select(h => $"• {h}"));
        var insight = AiInsight.Create(
            _tenantContext.TenantId,
            AiInsightType.PeriodComparison,
            cmp.Title,
            body,
            _clock.Today.AddDays(-30),
            _clock.Today);

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}
