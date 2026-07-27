using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Push;

[RequirePermission(Permission.ManageAlerts)]
public sealed record RegisterPushSubscriptionCommand(
    string Endpoint,
    string P256dh,
    string Auth) : IRequest<Result>;

public sealed class RegisterPushSubscriptionCommandHandler
    : IRequestHandler<RegisterPushSubscriptionCommand, Result>
{
    private readonly IPushSubscriptionRepository _subscriptions;
    private readonly ITenantContext _tenantContext;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _uow;

    public RegisterPushSubscriptionCommandHandler(
        IPushSubscriptionRepository subscriptions,
        ITenantContext tenantContext,
        ICurrentUser currentUser,
        IUnitOfWork uow)
    {
        _subscriptions = subscriptions;
        _tenantContext = tenantContext;
        _currentUser = currentUser;
        _uow = uow;
    }

    public async Task<Result> Handle(RegisterPushSubscriptionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.Endpoint)
            || string.IsNullOrWhiteSpace(request.P256dh)
            || string.IsNullOrWhiteSpace(request.Auth))
        {
            return Result.Failure(ApplicationErrors.Push.InvalidSubscription);
        }

        var existing = await _subscriptions.GetByEndpointAsync(
            _tenantContext.TenantId,
            request.Endpoint.Trim(),
            cancellationToken);

        if (existing is not null)
        {
            existing.UpdateKeys(request.P256dh, request.Auth);
        }
        else
        {
            var created = PushSubscription.Create(
                _tenantContext.TenantId,
                _currentUser.ExternalId.Value,
                request.Endpoint,
                request.P256dh,
                request.Auth);
            await _subscriptions.AddAsync(created, cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageAlerts)]
public sealed record UnregisterPushSubscriptionCommand(string Endpoint) : IRequest<Result>;

public sealed class UnregisterPushSubscriptionCommandHandler
    : IRequestHandler<UnregisterPushSubscriptionCommand, Result>
{
    private readonly IPushSubscriptionRepository _subscriptions;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UnregisterPushSubscriptionCommandHandler(
        IPushSubscriptionRepository subscriptions,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _subscriptions = subscriptions;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(UnregisterPushSubscriptionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.Endpoint))
            return Result.Failure(ApplicationErrors.Push.InvalidSubscription);

        var existing = await _subscriptions.GetByEndpointAsync(
            _tenantContext.TenantId,
            request.Endpoint.Trim(),
            cancellationToken);

        if (existing is not null)
        {
            await _subscriptions.RemoveAsync(existing, cancellationToken);
            await _uow.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
