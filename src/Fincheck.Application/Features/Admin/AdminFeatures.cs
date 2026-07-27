using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Admin;

[RequirePermission(Permission.AdminPanel)]
public sealed record ListTenantsQuery : IRequest<Result<IReadOnlyList<TenantDto>>>;

public sealed class ListTenantsQueryHandler : IRequestHandler<ListTenantsQuery, Result<IReadOnlyList<TenantDto>>>
{
    private readonly ITenantRepository _tenants;
    private readonly IIngestionMailbox _ingestionMailbox;

    public ListTenantsQueryHandler(ITenantRepository tenants, IIngestionMailbox ingestionMailbox)
    {
        _tenants = tenants;
        _ingestionMailbox = ingestionMailbox;
    }

    public async Task<Result<IReadOnlyList<TenantDto>>> Handle(ListTenantsQuery request, CancellationToken cancellationToken)
    {
        var tenants = await _tenants.ListAsync(cancellationToken);
        var dtos = tenants.Select(t => new TenantDto(
            t.Id.Value,
            t.Name,
            t.SchemaName,
            t.Plan,
            t.Status.ToString(),
            t.CreatedAt,
            _ingestionMailbox.FormatAddress(t.SchemaName))).ToList();

        return Result.Success<IReadOnlyList<TenantDto>>(dtos);
    }
}

[RequirePermission(Permission.AdminPanel)]
public sealed record GetSyncHealthQuery : IRequest<Result<SyncHealthDto>>;

public sealed class GetSyncHealthQueryHandler : IRequestHandler<GetSyncHealthQuery, Result<SyncHealthDto>>
{
    private readonly IBankConnectionRepository _connections;
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;

    public GetSyncHealthQueryHandler(
        IBankConnectionRepository connections,
        IBankAccountRepository accounts,
        ITenantContext tenantContext)
    {
        _connections = connections;
        _accounts = accounts;
        _tenantContext = tenantContext;
    }

    public async Task<Result<SyncHealthDto>> Handle(GetSyncHealthQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<SyncHealthDto>(ApplicationErrors.Common.TenantRequired);

        var connections = await _connections.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);

        var dto = new SyncHealthDto(
            connections.Count(c => c.Status == BankConnectionStatus.Connected),
            connections.Count(c => c.Status == BankConnectionStatus.Expired),
            accounts.MaxBy(a => a.LastSyncedAt)?.LastSyncedAt,
            accounts.Select(a => new BankAccountSyncStatusDto(a.Id.Value, a.BankName, a.LastSyncedAt)).ToList());

        return Result.Success(dto);
    }
}
