using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Subscriptions;

[RequirePermission(Permission.ManageBilling)]
public sealed record StartCheckoutCommand(SubscriptionPlan Plan) : IRequest<Result<CheckoutSession>>;

public sealed class StartCheckoutCommandHandler : IRequestHandler<StartCheckoutCommand, Result<CheckoutSession>>
{
    private readonly ISubscriptionGateway _gateway;
    private readonly ITenantContext _tenantContext;

    public StartCheckoutCommandHandler(ISubscriptionGateway gateway, ITenantContext tenantContext)
    {
        _gateway = gateway;
        _tenantContext = tenantContext;
    }

    public async Task<Result<CheckoutSession>> Handle(StartCheckoutCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<CheckoutSession>(ApplicationErrors.Common.TenantRequired);

        var session = await _gateway.StartCheckoutAsync(_tenantContext.TenantId, request.Plan, cancellationToken);
        return Result.Success(session);
    }
}

[RequirePermission(Permission.ManageBilling)]
public sealed record CancelSubscriptionCommand : IRequest<Result>;

public sealed class CancelSubscriptionCommandHandler : IRequestHandler<CancelSubscriptionCommand, Result>
{
    private readonly ISubscriptionGateway _gateway;
    private readonly ITenantRepository _tenants;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public CancelSubscriptionCommandHandler(
        ISubscriptionGateway gateway,
        ITenantRepository tenants,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _gateway = gateway;
        _tenants = tenants;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        await _gateway.CancelAsync(_tenantContext.TenantId, cancellationToken);

        var tenant = await _tenants.GetByIdAsync(_tenantContext.TenantId, cancellationToken);
        if (tenant is null)
            return Result.Failure(ApplicationErrors.Tenant.NotFound);

        tenant.Cancel();
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageBilling)]
public sealed record GetSubscriptionStatusQuery : IRequest<Result<SubscriptionStatusInfo>>;

public sealed class GetSubscriptionStatusQueryHandler
    : IRequestHandler<GetSubscriptionStatusQuery, Result<SubscriptionStatusInfo>>
{
    private readonly ISubscriptionGateway _gateway;
    private readonly ITenantContext _tenantContext;

    public GetSubscriptionStatusQueryHandler(ISubscriptionGateway gateway, ITenantContext tenantContext)
    {
        _gateway = gateway;
        _tenantContext = tenantContext;
    }

    public async Task<Result<SubscriptionStatusInfo>> Handle(
        GetSubscriptionStatusQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<SubscriptionStatusInfo>(ApplicationErrors.Common.TenantRequired);

        var status = await _gateway.GetStatusAsync(_tenantContext.TenantId, cancellationToken);
        return Result.Success(status);
    }
}
