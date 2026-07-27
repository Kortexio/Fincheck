using Fincheck.Application.Abstractions;
using MediatR;

namespace Fincheck.Application.Behaviors;

public sealed class TenantResolutionBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ITenantResolver _tenantResolver;

    public TenantResolutionBehavior(ITenantResolver tenantResolver) =>
        _tenantResolver = tenantResolver;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        await _tenantResolver.EnsureTenantAsync(cancellationToken);
        return await next();
    }
}
