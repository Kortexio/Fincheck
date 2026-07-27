using System.Collections.Concurrent;
using System.Reflection;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Behaviors;

public sealed class AuthorizationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly ConcurrentDictionary<Type, Permission?> PermissionCache = new();

    private readonly IAuthorizationService _authorization;
    private readonly ITenantContext _tenantContext;
    private readonly ICurrentUser _currentUser;
    private readonly IMembershipResolver _membershipResolver;
    private readonly IAccessAuditLogRepository _auditLogs;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public AuthorizationBehavior(
        IAuthorizationService authorization,
        ITenantContext tenantContext,
        ICurrentUser currentUser,
        IMembershipResolver membershipResolver,
        IAccessAuditLogRepository auditLogs,
        IClock clock,
        IUnitOfWork uow)
    {
        _authorization = authorization;
        _tenantContext = tenantContext;
        _currentUser = currentUser;
        _membershipResolver = membershipResolver;
        _auditLogs = auditLogs;
        _clock = clock;
        _uow = uow;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var permission = ResolveRequiredPermission();
        if (permission is null)
            return await next();

        if (!_currentUser.IsAuthenticated)
            return Deny(ApplicationErrors.Common.Unauthorized);

        var decision = await _authorization.EvaluateAsync(
            new AccessRequest(
                permission.Value,
                _tenantContext.HasTenant ? _tenantContext.TenantId : null,
                _currentUser.ExternalId,
                ResourceType: typeof(TRequest).Name),
            cancellationToken);

        await WriteAuditAsync(permission.Value, decision, cancellationToken);

        if (decision.IsPermitted)
            return await next();

        return Deny(ApplicationErrors.Common.Forbidden);
    }

    private async Task WriteAuditAsync(
        Permission permission,
        AuthorizationDecision decision,
        CancellationToken ct)
    {
        if (!_tenantContext.HasTenant)
            return;

        var membership = await _membershipResolver.ResolveAsync(
            _currentUser.ExternalId,
            _tenantContext.TenantId,
            ct);
        if (membership is null)
            return;

        var action = decision.IsPermitted ? "Permit" : "Deny";
        var log = AccessAuditLog.Create(
            _tenantContext.TenantId,
            membership.Id,
            action,
            typeof(TRequest).Name,
            decision.Reason,
            permission,
            decision.PolicyId,
            _clock.UtcNow);

        await _auditLogs.AddAsync(log, ct);
        await _uow.SaveChangesAsync(ct);
    }

    private Permission? ResolveRequiredPermission()
    {
        return PermissionCache.GetOrAdd(typeof(TRequest), static requestType =>
        {
            var onRequest = requestType.GetCustomAttribute<RequirePermissionAttribute>();
            if (onRequest is not null)
                return onRequest.Permission;

            var handlerInterface = typeof(IRequestHandler<,>).MakeGenericType(requestType, typeof(TResponse));
            var handlerType = requestType.Assembly
                .GetTypes()
                .FirstOrDefault(t => !t.IsAbstract && !t.IsInterface && handlerInterface.IsAssignableFrom(t));

            return handlerType?.GetCustomAttribute<RequirePermissionAttribute>()?.Permission;
        });
    }

    private TResponse Deny(Error error)
    {
        if (typeof(TResponse) == typeof(Result))
            return (TResponse)(object)Result.Failure(error);

        if (typeof(TResponse).IsGenericType &&
            typeof(TResponse).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var failureMethod = typeof(Result)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == nameof(Result.Failure) && m.IsGenericMethodDefinition)
                .MakeGenericMethod(typeof(TResponse).GetGenericArguments()[0]);

            return (TResponse)failureMethod.Invoke(null, [error])!;
        }

        throw new UnauthorizedAccessException(error.Message);
    }
}
