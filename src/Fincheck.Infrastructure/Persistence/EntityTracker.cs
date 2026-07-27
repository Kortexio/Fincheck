namespace Fincheck.Infrastructure.Persistence;

/// <summary>
/// Syncs mutated domain aggregates back onto tracked EF persistence rows before SaveChanges.
/// </summary>
public interface IChangeSync
{
    void SyncChanges();
}

internal sealed class EntityTracker : IChangeSync
{
    private readonly List<Action> _syncActions = [];

    public void Track(Action sync) => _syncActions.Add(sync);

    public void SyncChanges()
    {
        foreach (var action in _syncActions)
            action();
    }
}
