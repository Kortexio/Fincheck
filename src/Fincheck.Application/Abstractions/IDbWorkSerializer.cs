namespace Fincheck.Application.Abstractions;

/// <summary>
/// Serializes EF Core work on Blazor Server circuits (scoped DbContext is not thread-safe).
/// </summary>
public interface IDbWorkSerializer
{
    Task<T> SerializeAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
    Task SerializeAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);
}
