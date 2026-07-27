namespace Fincheck.Application.Abstractions;

/// <summary>
/// Resolves the current tenant into <see cref="ITenantContext"/> for the active request/circuit.
/// </summary>
public interface ITenantResolver
{
    Task EnsureTenantAsync(CancellationToken cancellationToken = default);
}
