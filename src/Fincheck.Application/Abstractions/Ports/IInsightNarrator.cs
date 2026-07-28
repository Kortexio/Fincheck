using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public sealed record InsightNarrative(string Title, string Body, decimal Confidence = 70m);

/// <summary>Turns structured facts JSON into a Portuguese title/body. Never recalculates numbers.</summary>
public interface IInsightNarrator
{
    Task<InsightNarrative?> NarrateAsync(
        AiInsightType type,
        string factsJson,
        string fallbackTitle,
        string fallbackBody,
        CancellationToken ct = default);
}
