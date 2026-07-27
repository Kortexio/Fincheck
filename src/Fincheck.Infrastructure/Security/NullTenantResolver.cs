using Fincheck.Application.Abstractions;

namespace Fincheck.Infrastructure.Security;

/// <summary>No-op resolver for background jobs that set tenant explicitly.</summary>
public sealed class NullTenantResolver : ITenantResolver
{
    public Task EnsureTenantAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
