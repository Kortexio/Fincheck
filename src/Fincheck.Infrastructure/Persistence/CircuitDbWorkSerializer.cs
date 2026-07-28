using Fincheck.Application.Abstractions;

namespace Fincheck.Infrastructure.Persistence;

public sealed class CircuitDbWorkSerializer : IDbWorkSerializer
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly AsyncLocal<int> _depth = new();

    public async Task<T> SerializeAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        var acquired = false;
        if (_depth.Value == 0)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            acquired = true;
        }

        _depth.Value++;
        try
        {
            return await action(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _depth.Value--;
            if (acquired)
                _gate.Release();
        }
    }

    public async Task SerializeAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        await SerializeAsync(async ct =>
        {
            await action(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }
}
