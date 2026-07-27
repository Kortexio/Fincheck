using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Audit;

[RequirePermission(Permission.ManageSettings)]
public sealed record ListActionAuditLogsQuery(int Take = 100) : IRequest<Result<IReadOnlyList<AccessAuditLogDto>>>;

public sealed class ListActionAuditLogsQueryHandler
    : IRequestHandler<ListActionAuditLogsQuery, Result<IReadOnlyList<AccessAuditLogDto>>>
{
    private readonly IAccessAuditLogRepository _auditLogs;
    private readonly ITenantContext _tenantContext;

    public ListActionAuditLogsQueryHandler(IAccessAuditLogRepository auditLogs, ITenantContext tenantContext)
    {
        _auditLogs = auditLogs;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<AccessAuditLogDto>>> Handle(
        ListActionAuditLogsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<AccessAuditLogDto>>(ApplicationErrors.Common.TenantRequired);

        var take = Math.Clamp(request.Take, 1, 500);
        var items = await _auditLogs.ListByTenantAsync(_tenantContext.TenantId, take, cancellationToken);
        var dtos = items.Select(l => new AccessAuditLogDto(
            l.Id.Value,
            l.Action,
            l.Target,
            l.Reason,
            l.Permission?.ToString(),
            l.OccurredAt)).ToList();

        return Result.Success<IReadOnlyList<AccessAuditLogDto>>(dtos);
    }
}
