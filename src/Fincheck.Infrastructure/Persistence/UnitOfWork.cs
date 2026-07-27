using Fincheck.Application.Abstractions;

namespace Fincheck.Infrastructure.Persistence;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly FincheckDbContext _db;
    private readonly IEnumerable<IChangeSync> _syncs;

    public UnitOfWork(FincheckDbContext db, IEnumerable<IChangeSync> syncs)
    {
        _db = db;
        _syncs = syncs;
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        foreach (var sync in _syncs)
            sync.SyncChanges();

        await _db.SaveChangesAsync(ct);
    }
}
