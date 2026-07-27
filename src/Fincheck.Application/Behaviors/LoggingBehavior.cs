using Fincheck.Application.Abstractions;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Fincheck.Application.Behaviors;

public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;
    private readonly ITenantContext _tenantContext;

    public LoggingBehavior(
        ILogger<LoggingBehavior<TRequest, TResponse>> logger,
        ITenantContext tenantContext)
    {
        _logger = logger;
        _tenantContext = tenantContext;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var tenant = _tenantContext.HasTenant ? _tenantContext.TenantId.Value.ToString() : "none";

        _logger.LogInformation("Handling {RequestName} for tenant {TenantId}", requestName, tenant);

        try
        {
            var response = await next();
            _logger.LogInformation("Handled {RequestName} for tenant {TenantId}", requestName, tenant);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling {RequestName} for tenant {TenantId}", requestName, tenant);
            throw;
        }
    }
}
