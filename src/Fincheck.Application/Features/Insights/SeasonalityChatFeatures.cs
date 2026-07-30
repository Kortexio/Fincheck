using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Application.Models;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Insights;

[RequirePermission(Permission.GenerateInsights)]
public sealed record DetectSeasonalityCommand : IRequest<Result<Guid>>;

public sealed class DetectSeasonalityCommandHandler : IRequestHandler<DetectSeasonalityCommand, Result<Guid>>
{
    private readonly IAiInsightGenerator _ai;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public DetectSeasonalityCommandHandler(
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

    public async Task<Result<Guid>> Handle(DetectSeasonalityCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var result = await _ai.DetectSeasonalityAsync(_tenantContext.TenantId, cancellationToken);
        var body = result.Summary;
        if (result.MonthlyAverages.Count > 0)
        {
            body += "\n\n" + string.Join("\n", result.MonthlyAverages.Select(m =>
                $"• {m.Year}-{m.Month:00}: total {m.TotalOutflow:0.00} {m.Currency}, avg/day {m.AverageDailyOutflow:0.00}"));
        }

        if (result.PeakMonths.Count > 0)
            body += "\n\nPeak months: " + string.Join(", ", result.PeakMonths);

        var insight = AiInsight.Create(
            _tenantContext.TenantId,
            AiInsightType.Seasonality,
            result.Title,
            body,
            _clock.Today.AddMonths(-12),
            _clock.Today);

        await _insights.AddAsync(insight, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(insight.Id.Value);
    }
}

[RequirePermission(Permission.ViewInsights)]
public sealed record AskFinancialChatQuery(string Question, string? SessionId = null)
    : IRequest<Result<FinancialChatReply>>;

public sealed class AskFinancialChatQueryHandler : IRequestHandler<AskFinancialChatQuery, Result<FinancialChatReply>>
{
    private readonly IFinancialChat _chat;
    private readonly ITenantContext _tenantContext;
    private readonly IPlanGate _planGate;

    public AskFinancialChatQueryHandler(IFinancialChat chat, ITenantContext tenantContext, IPlanGate planGate)
    {
        _chat = chat;
        _tenantContext = tenantContext;
        _planGate = planGate;
    }

    public async Task<Result<FinancialChatReply>> Handle(AskFinancialChatQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<FinancialChatReply>(ApplicationErrors.Common.TenantRequired);

        var gate = await _planGate.EnsureActiveAsync(cancellationToken);
        if (gate.IsFailure)
            return Result.Failure<FinancialChatReply>(gate.Error);

        if (string.IsNullOrWhiteSpace(request.Question))
            return Result.Failure<FinancialChatReply>(Error.Validation("Chat.QuestionRequired", "A question is required."));

        var reply = await _chat.AskAsync(
            _tenantContext.TenantId,
            request.Question.Trim(),
            request.SessionId,
            userId: null,
            cancellationToken);
        return Result.Success(reply);
    }
}
