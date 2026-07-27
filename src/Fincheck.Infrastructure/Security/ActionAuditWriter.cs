using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Infrastructure.Security;

public sealed class ActionAuditWriter : IActionAuditWriter
{
    private readonly IAccessAuditLogRepository _auditLogs;
    private readonly ITenantContext _tenantContext;
    private readonly ICurrentUser _currentUser;
    private readonly IMembershipResolver _membershipResolver;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public ActionAuditWriter(
        IAccessAuditLogRepository auditLogs,
        ITenantContext tenantContext,
        ICurrentUser currentUser,
        IMembershipResolver membershipResolver,
        IClock clock,
        IUnitOfWork uow)
    {
        _auditLogs = auditLogs;
        _tenantContext = tenantContext;
        _currentUser = currentUser;
        _membershipResolver = membershipResolver;
        _clock = clock;
        _uow = uow;
    }

    public async Task WriteAsync(
        string action,
        string target,
        string reason,
        Permission? permission = null,
        CancellationToken ct = default)
    {
        if (!_tenantContext.HasTenant || !_currentUser.IsAuthenticated)
            return;

        var membership = await _membershipResolver.ResolveAsync(
            _currentUser.ExternalId,
            _tenantContext.TenantId,
            ct);
        if (membership is null)
            return;

        var log = AccessAuditLog.Create(
            _tenantContext.TenantId,
            membership.Id,
            action,
            target,
            reason,
            permission,
            policyVersionId: null,
            _clock.UtcNow);

        await _auditLogs.AddAsync(log, ct);
        await _uow.SaveChangesAsync(ct);
    }
}
