using System.Collections.Concurrent;
using System.Reflection;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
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

    public AuthorizationBehavior(
        IAuthorizationService authorization,
        ITenantContext tenantContext,
        ICurrentUser currentUser)
    {
        _authorization = authorization;
        _tenantContext = tenantContext;
        _currentUser = currentUser;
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

        if (decision.IsPermitted)
            return await next();

        return Deny(ApplicationErrors.Common.Forbidden);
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
