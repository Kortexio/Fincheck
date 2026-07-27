using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public sealed record AccessRequest(
    Permission Permission,
    TenantId? TenantId,
    ExternalUserId SubjectExternalId,
    string? ResourceType = null,
    string? ResourceId = null);

public sealed record AuthorizationDecision(
    bool IsPermitted,
    string PolicyId,
    string Reason);

public interface IAuthorizationService
{
    Task<AuthorizationDecision> EvaluateAsync(AccessRequest request, CancellationToken ct = default);
}
