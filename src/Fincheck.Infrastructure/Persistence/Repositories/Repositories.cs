using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Persistence.Entities;
using Fincheck.Infrastructure.Persistence.Mappers;
using Fincheck.Shared;
using Microsoft.EntityFrameworkCore;

namespace Fincheck.Infrastructure.Persistence.Repositories;

public sealed class TenantRepository : ITenantRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public TenantRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Tenant?> GetByIdAsync(TenantId id, CancellationToken ct = default)
    {
        var row = await _db.Tenants.FirstOrDefaultAsync(x => x.Id == id.Value, ct);
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }

    public async Task<IReadOnlyList<Tenant>> ListAsync(CancellationToken ct = default)
    {
        var rows = await _db.Tenants.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        return rows.Select(DomainMappers.ToDomain).ToList();
    }

    public async Task AddAsync(Tenant tenant, CancellationToken ct = default)
    {
        await _db.Tenants.AddAsync(DomainMappers.ToPersistence(tenant), ct);
    }
}

public sealed class CompanyRepository : ICompanyRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public CompanyRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Company?> GetByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Companies.FirstOrDefaultAsync(x => x.TenantId == tenantId.Value, ct);
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }

    public async Task AddAsync(Company company, CancellationToken ct = default) =>
        await _db.Companies.AddAsync(DomainMappers.ToPersistence(company), ct);
}

public sealed class MembershipRepository : IMembershipRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public MembershipRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Membership?> GetByIdAsync(MembershipId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Memberships.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<Membership?> GetByExternalUserAsync(ExternalUserId externalId, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Memberships.FirstOrDefaultAsync(
            x => x.ExternalId == externalId.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<Membership>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.Memberships.Where(x => x.TenantId == tenantId.Value).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<Membership>> ListByExternalUserAsync(ExternalUserId externalId, CancellationToken ct = default)
    {
        var rows = await _db.Memberships.Where(x => x.ExternalId == externalId.Value).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<Membership>> ListByEmailAsync(global::Fincheck.Domain.ValueObjects.Email email, CancellationToken ct = default)
    {
        var value = email.Value;
        var rows = await _db.Memberships
            .Where(x => x.Email.ToLower() == value.ToLower())
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Membership membership, CancellationToken ct = default) =>
        await _db.Memberships.AddAsync(DomainMappers.ToPersistence(membership), ct);

    private Membership? Track(MembershipEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class RoleRepository : IRoleRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public RoleRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Role?> GetByIdAsync(RoleId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Roles.Include(x => x.Permissions)
            .FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<Role?> GetByNameAsync(string name, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Roles.Include(x => x.Permissions)
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Name == name, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<Role>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.Roles.Include(x => x.Permissions)
            .Where(x => x.TenantId == tenantId.Value)
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Role role, CancellationToken ct = default) =>
        await _db.Roles.AddAsync(DomainMappers.ToPersistence(role), ct);

    public async Task AddRangeAsync(IEnumerable<Role> roles, CancellationToken ct = default) =>
        await _db.Roles.AddRangeAsync(roles.Select(DomainMappers.ToPersistence), ct);

    private Role? Track(RoleEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class BankConnectionRepository : IBankConnectionRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public BankConnectionRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<BankConnection?> GetByIdAsync(BankConnectionId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.BankConnections.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<BankConnection?> FindByIdAsync(BankConnectionId id, CancellationToken ct = default)
    {
        var row = await _db.BankConnections.FirstOrDefaultAsync(x => x.Id == id.Value, ct);
        return Track(row);
    }

    public async Task<BankConnection?> FindByExternalConnectionIdAsync(string externalConnectionId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(externalConnectionId))
            return null;

        var row = await _db.BankConnections.FirstOrDefaultAsync(
            x => x.ExternalConnectionId == externalConnectionId,
            ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<BankConnection>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.BankConnections.Where(x => x.TenantId == tenantId.Value).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(BankConnection connection, CancellationToken ct = default) =>
        await _db.BankConnections.AddAsync(DomainMappers.ToPersistence(connection), ct);

    private BankConnection? Track(BankConnectionEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class BankAccountRepository : IBankAccountRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public BankAccountRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<BankAccount?> GetByIdAsync(BankAccountId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.BankAccounts.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<BankAccount>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.BankAccounts.Where(x => x.TenantId == tenantId.Value).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(BankAccount account, CancellationToken ct = default) =>
        await _db.BankAccounts.AddAsync(DomainMappers.ToPersistence(account), ct);

    public async Task AddRangeAsync(IEnumerable<BankAccount> accounts, CancellationToken ct = default) =>
        await _db.BankAccounts.AddRangeAsync(accounts.Select(DomainMappers.ToPersistence), ct);

    public async Task DeleteAsync(BankAccountId id, TenantId tenantId, CancellationToken ct = default)
    {
        // Clear invoice matches pointing at this account's transactions, then txs, then account.
        var txIds = await _db.BankTransactions
            .Where(t => t.TenantId == tenantId.Value && t.BankAccountId == id.Value)
            .Select(t => t.Id)
            .ToListAsync(ct);

        if (txIds.Count > 0)
        {
            await _db.Invoices
                .Where(i => i.TenantId == tenantId.Value
                            && i.MatchedBankTransactionId != null
                            && txIds.Contains(i.MatchedBankTransactionId.Value))
                .ExecuteUpdateAsync(
                    s => s.SetProperty(i => i.MatchedBankTransactionId, (Guid?)null),
                    ct);

            await _db.BankTransactions
                .Where(t => t.TenantId == tenantId.Value && t.BankAccountId == id.Value)
                .ExecuteDeleteAsync(ct);
        }

        await _db.BankAccounts
            .Where(a => a.Id == id.Value && a.TenantId == tenantId.Value)
            .ExecuteDeleteAsync(ct);
    }

    private BankAccount? Track(BankAccountEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class BankTransactionRepository : IBankTransactionRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public BankTransactionRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<BankTransaction?> GetByIdAsync(BankTransactionId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.BankTransactions.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<BankTransaction>> ListByIdsAsync(
        TenantId tenantId,
        IReadOnlyList<Guid> ids,
        CancellationToken ct = default)
    {
        if (ids.Count == 0)
            return [];

        var idSet = ids.ToHashSet();
        var rows = await _db.BankTransactions
            .Where(x => x.TenantId == tenantId.Value && idSet.Contains(x.Id))
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<PagedResult<BankTransaction>> ListAsync(TenantId tenantId, BankTransactionFilter filter, CancellationToken ct = default)
    {
        var q = _db.BankTransactions.Where(x => x.TenantId == tenantId.Value);

        if (filter.From is not null)
        {
            var from = filter.From.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            q = q.Where(x => x.BookedAt >= from);
        }

        if (filter.To is not null)
        {
            var to = filter.To.Value.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
            q = q.Where(x => x.BookedAt <= to);
        }

        if (filter.AccountId is not null)
            q = q.Where(x => x.BankAccountId == filter.AccountId.Value.Value);

        if (filter.CategoryId is not null)
            q = q.Where(x => x.CategoryId == filter.CategoryId.Value.Value);

        if (filter.AnomaliesOnly == true)
            q = q.Where(x => x.IsAnomaly);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            q = q.Where(x => x.Description.Contains(term));
        }

        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize < 1 ? 50 : filter.PageSize;
        var total = await q.CountAsync(ct);
        // Client-side order/page: SQLite + DateTimeOffset ORDER BY is unreliable even with converters.
        var rows = (await q.ToListAsync(ct))
            .OrderByDescending(x => x.BookedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var items = rows.Select(r => Track(r)!).ToList()!;
        return new PagedResult<BankTransaction>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<BankTransaction>> ListUncategorizedAsync(TenantId tenantId, int take, CancellationToken ct = default)
    {
        var rows = (await _db.BankTransactions
                .Where(x => x.TenantId == tenantId.Value && !x.IsCategorized)
                .ToListAsync(ct))
            .OrderByDescending(x => x.BookedAt)
            .Take(take)
            .ToList();
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<BankTransaction>> ListByPeriodAsync(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var fromDt = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toDt = to.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        var rows = (await _db.BankTransactions
                .Where(x => x.TenantId == tenantId.Value && x.BookedAt >= fromDt && x.BookedAt <= toDt)
                .ToListAsync(ct))
            .OrderBy(x => x.BookedAt)
            .ToList();
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(BankTransaction transaction, CancellationToken ct = default) =>
        await _db.BankTransactions.AddAsync(DomainMappers.ToPersistence(transaction), ct);

    public async Task AddRangeAsync(IEnumerable<BankTransaction> transactions, CancellationToken ct = default) =>
        await _db.BankTransactions.AddRangeAsync(transactions.Select(DomainMappers.ToPersistence), ct);

    private BankTransaction? Track(BankTransactionEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class CategoryRepository : ICategoryRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public CategoryRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Category?> GetByIdAsync(CategoryId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Categories.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<Category?> GetByNameAsync(string name, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Categories.FirstOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Name == name, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<Category>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.Categories.Where(x => x.TenantId == tenantId.Value).OrderBy(x => x.Name).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Category category, CancellationToken ct = default) =>
        await _db.Categories.AddAsync(DomainMappers.ToPersistence(category), ct);

    private Category? Track(CategoryEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class CategorizationRuleRepository : ICategorizationRuleRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public CategorizationRuleRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<CategorizationRule?> GetByIdAsync(
        CategorizationRuleId id,
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var row = await _db.CategorizationRules
            .FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<CategorizationRule>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.CategorizationRules
            .Where(x => x.TenantId == tenantId.Value)
            .OrderByDescending(x => x.Priority)
            .ThenBy(x => x.Name)
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<CategorizationRule>> ListEnabledAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.CategorizationRules
            .Where(x => x.TenantId == tenantId.Value && x.IsEnabled)
            .OrderByDescending(x => x.Priority)
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(CategorizationRule rule, CancellationToken ct = default) =>
        await _db.CategorizationRules.AddAsync(DomainMappers.ToPersistence(rule), ct);

    public async Task DeleteAsync(CategorizationRule rule, CancellationToken ct = default)
    {
        var row = await _db.CategorizationRules
            .FirstOrDefaultAsync(x => x.Id == rule.Id.Value && x.TenantId == rule.TenantId.Value, ct);
        if (row is not null)
            _db.CategorizationRules.Remove(row);
    }

    private CategorizationRule? Track(CategorizationRuleEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class SupplierRepository : ISupplierRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public SupplierRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Supplier?> GetByIdAsync(SupplierId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Suppliers.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<Supplier?> FindByNameOrNifAsync(TenantId tenantId, string name, Nif? nif, CancellationToken ct = default)
    {
        var q = _db.Suppliers.Where(x => x.TenantId == tenantId.Value);
        if (nif is not null)
        {
            var nifValue = nif.Value;
            var byNif = await q.FirstOrDefaultAsync(x => x.Nif == nifValue, ct);
            if (byNif is not null) return Track(byNif);
        }

        var row = await q.FirstOrDefaultAsync(x => x.Name == name, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<Supplier>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.Suppliers.Where(x => x.TenantId == tenantId.Value).OrderBy(x => x.Name).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Supplier supplier, CancellationToken ct = default) =>
        await _db.Suppliers.AddAsync(DomainMappers.ToPersistence(supplier), ct);

    private Supplier? Track(SupplierEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class InvoiceRepository : IInvoiceRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public InvoiceRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Invoice?> GetByIdAsync(InvoiceId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Invoices.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<Invoice>> GetPendingReviewAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var status = (int)InvoiceStatus.PendingReview;
        var rows = await _db.Invoices.Where(x => x.TenantId == tenantId.Value && x.Status == status).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<Invoice>> ListAsync(TenantId tenantId, InvoiceStatus? status, DateOnly? dueBefore, CancellationToken ct = default)
    {
        var q = _db.Invoices.Where(x => x.TenantId == tenantId.Value);
        if (status is not null)
            q = q.Where(x => x.Status == (int)status.Value);
        if (dueBefore is not null)
            q = q.Where(x => x.DueDate <= dueBefore.Value);

        var rows = await q.OrderBy(x => x.DueDate).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<Invoice>> GetAccountsPayableAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var statuses = new[] { (int)InvoiceStatus.Approved, (int)InvoiceStatus.Overdue };
        var rows = await _db.Invoices
            .Where(x => x.TenantId == tenantId.Value && statuses.Contains(x.Status))
            .OrderBy(x => x.DueDate)
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Invoice invoice, CancellationToken ct = default) =>
        await _db.Invoices.AddAsync(DomainMappers.ToPersistence(invoice), ct);

    private Invoice? Track(InvoiceEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class DocumentRepository : IDocumentRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public DocumentRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Document?> GetByIdAsync(DocumentId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Documents.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<Document?> FindByInvoiceIdAsync(InvoiceId invoiceId, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Documents.FirstOrDefaultAsync(
            x => x.TenantId == tenantId.Value && x.InvoiceId == invoiceId.Value,
            ct);
        return Track(row);
    }

    public Task<bool> ExistsByContentHashAsync(TenantId tenantId, string contentHash, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(contentHash))
            return Task.FromResult(false);

        var hash = contentHash.Trim().ToLowerInvariant();
        return _db.Documents.AsNoTracking().AnyAsync(
            x => x.TenantId == tenantId.Value && x.ContentHash == hash,
            ct);
    }

    public async Task<IReadOnlyList<Document>> ListPendingReviewAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var status = (int)DocumentStatus.NeedsReview;
        var rows = await _db.Documents.Where(x => x.TenantId == tenantId.Value && x.Status == status).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Document document, CancellationToken ct = default) =>
        await _db.Documents.AddAsync(DomainMappers.ToPersistence(document), ct);

    private Document? Track(DocumentEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class AiInsightRepository : IAiInsightRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public AiInsightRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<AiInsight?> GetByIdAsync(AiInsightId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.AiInsights
            .FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<AiInsight>> ListAsync(
        TenantId tenantId,
        AiInsightType? type = null,
        bool includeDismissed = false,
        CancellationToken ct = default)
    {
        var q = _db.AiInsights.AsNoTracking().Where(x => x.TenantId == tenantId.Value);
        if (type is not null)
            q = q.Where(x => x.Type == (int)type.Value);
        if (!includeDismissed)
            q = q.Where(x => x.Status == (int)AiInsightStatus.Active);

        var rows = (await q.ToListAsync(ct))
            .OrderByDescending(x => x.GeneratedAt)
            .ToList();
        return rows.Select(DomainMappers.ToDomain).ToList();
    }

    public async Task AddAsync(AiInsight insight, CancellationToken ct = default) =>
        await _db.AiInsights.AddAsync(DomainMappers.ToPersistence(insight), ct);

    private AiInsight? Track(AiInsightEntity? row)
    {
        if (row is null)
            return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class AlertRuleRepository : IAlertRuleRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public AlertRuleRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<AlertRule?> GetByIdAsync(AlertRuleId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.AlertRules.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<AlertRule>> ListEnabledAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.AlertRules.Where(x => x.TenantId == tenantId.Value && x.IsEnabled).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task<IReadOnlyList<AlertRule>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.AlertRules.Where(x => x.TenantId == tenantId.Value).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(AlertRule rule, CancellationToken ct = default) =>
        await _db.AlertRules.AddAsync(DomainMappers.ToPersistence(rule), ct);

    private AlertRule? Track(AlertRuleEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class AlertRepository : IAlertRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public AlertRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<Alert?> GetByIdAsync(AlertId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.Alerts.FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<Alert>> ListAsync(TenantId tenantId, bool? unreadOnly, CancellationToken ct = default)
    {
        var q = _db.Alerts.Where(x => x.TenantId == tenantId.Value);
        if (unreadOnly == true)
            q = q.Where(x => !x.IsRead);

        var rows = (await q.ToListAsync(ct))
            .OrderByDescending(x => x.CreatedAt)
            .ToList();
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(Alert alert, CancellationToken ct = default) =>
        await _db.Alerts.AddAsync(DomainMappers.ToPersistence(alert), ct);

    private Alert? Track(AlertEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class CashFlowForecastRepository : ICashFlowForecastRepository
{
    private readonly FincheckDbContext _db;

    public CashFlowForecastRepository(FincheckDbContext db) => _db = db;

    public async Task<CashFlowForecast?> GetLatestAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var row = (await _db.CashFlowForecasts.AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value)
                .ToListAsync(ct))
            .OrderByDescending(x => x.GeneratedAt)
            .FirstOrDefault();
        return row is null ? null : DomainMappers.ToDomain(row);
    }

    public async Task AddAsync(CashFlowForecast forecast, CancellationToken ct = default) =>
        await _db.CashFlowForecasts.AddAsync(DomainMappers.ToPersistence(forecast), ct);
}

public sealed class EmailIngestionLogRepository : IEmailIngestionLogRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public EmailIngestionLogRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public Task<bool> ExistsByMessageIdAsync(TenantId tenantId, string messageId, CancellationToken ct = default) =>
        _db.EmailIngestionLogs.AnyAsync(x => x.TenantId == tenantId.Value && x.MessageId == messageId, ct);

    public async Task AddAsync(EmailIngestionLog log, CancellationToken ct = default)
    {
        var entity = DomainMappers.ToPersistence(log);
        await _db.EmailIngestionLogs.AddAsync(entity, ct);
        _tracker.Track(() => DomainMappers.Apply(log, entity));
    }
}

public sealed class AccessAuditLogRepository : IAccessAuditLogRepository
{
    private readonly FincheckDbContext _db;

    public AccessAuditLogRepository(FincheckDbContext db) => _db = db;

    public async Task AddAsync(AccessAuditLog log, CancellationToken ct = default) =>
        await _db.AccessAuditLogs.AddAsync(DomainMappers.ToPersistence(log), ct);

    public async Task<IReadOnlyList<AccessAuditLog>> ListByTenantAsync(
        TenantId tenantId,
        int take = 100,
        CancellationToken ct = default)
    {
        var limit = take < 1 ? 100 : take;
        var rows = await _db.AccessAuditLogs
            .Where(x => x.TenantId == tenantId.Value)
            .OrderByDescending(x => x.OccurredAt)
            .Take(limit)
            .ToListAsync(ct);
        return rows.Select(DomainMappers.ToDomain).ToList();
    }
}

public sealed class ApiKeyRepository : IApiKeyRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public ApiKeyRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task AddAsync(ApiKey key, CancellationToken ct = default) =>
        await _db.ApiKeys.AddAsync(DomainMappers.ToPersistence(key), ct);

    public async Task<ApiKey?> GetByIdAsync(ApiKeyId id, TenantId tenantId, CancellationToken ct = default)
    {
        var row = await _db.ApiKeys
            .FirstOrDefaultAsync(x => x.Id == id.Value && x.TenantId == tenantId.Value, ct);
        return Track(row);
    }

    public async Task<ApiKey?> GetByHashAsync(string keyHash, CancellationToken ct = default)
    {
        var row = await _db.ApiKeys.FirstOrDefaultAsync(x => x.KeyHash == keyHash, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<ApiKey>> ListByTenantAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var rows = await _db.ApiKeys
            .Where(x => x.TenantId == tenantId.Value)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public Task UpdateAsync(ApiKey key, CancellationToken ct = default)
    {
        // Changes are synced via IChangeSync when the entity was loaded through Track.
        // For safety, ensure the tracked row reflects current domain state.
        _tracker.SyncChanges();
        return Task.CompletedTask;
    }

    private ApiKey? Track(ApiKeyEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}

public sealed class PushSubscriptionRepository : IPushSubscriptionRepository, IChangeSync
{
    private readonly FincheckDbContext _db;
    private readonly EntityTracker _tracker = new();

    public PushSubscriptionRepository(FincheckDbContext db) => _db = db;

    public void SyncChanges() => _tracker.SyncChanges();

    public async Task<PushSubscription?> GetByEndpointAsync(
        TenantId tenantId,
        string endpoint,
        CancellationToken ct = default)
    {
        var row = await _db.PushSubscriptions
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Endpoint == endpoint, ct);
        return Track(row);
    }

    public async Task<IReadOnlyList<PushSubscription>> ListByTenantAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var rows = await _db.PushSubscriptions
            .Where(x => x.TenantId == tenantId.Value)
            .ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList()!;
    }

    public async Task AddAsync(PushSubscription subscription, CancellationToken ct = default) =>
        await _db.PushSubscriptions.AddAsync(DomainMappers.ToPersistence(subscription), ct);

    public async Task RemoveAsync(PushSubscription subscription, CancellationToken ct = default)
    {
        var row = await _db.PushSubscriptions
            .FirstOrDefaultAsync(
                x => x.Id == subscription.Id.Value && x.TenantId == subscription.TenantId.Value,
                ct);
        if (row is not null)
            _db.PushSubscriptions.Remove(row);
    }

    private PushSubscription? Track(PushSubscriptionEntity? row)
    {
        if (row is null) return null;
        var domain = DomainMappers.ToDomain(row);
        _tracker.Track(() => DomainMappers.Apply(domain, row));
        return domain;
    }
}
