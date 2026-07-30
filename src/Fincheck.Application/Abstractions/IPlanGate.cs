using Fincheck.Shared;

namespace Fincheck.Application.Abstractions;

/// <summary>
/// Gate that blocks premium actions (banking sync, financial chat, etc.) when the current
/// tenant's subscription is not active (e.g. payment lapsed and tenant was suspended).
/// </summary>
public interface IPlanGate
{
    Task<Result> EnsureActiveAsync(CancellationToken ct = default);
}
