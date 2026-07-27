using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Banking;

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record StartBankConnectionCommand(string Provider) : IRequest<Result<string>>;

public sealed class StartBankConnectionCommandHandler : IRequestHandler<StartBankConnectionCommand, Result<string>>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public StartBankConnectionCommandHandler(
        IBankAggregator aggregator,
        IBankConnectionRepository connections,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _aggregator = aggregator;
        _connections = connections;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<string>> Handle(StartBankConnectionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<string>(ApplicationErrors.Common.TenantRequired);

        var connection = BankConnection.CreatePending(_tenantContext.TenantId, request.Provider);
        await _connections.AddAsync(connection, cancellationToken);

        var session = await _aggregator.StartConnectionAsync(
            _tenantContext.TenantId,
            request.Provider,
            connection.Id,
            cancellationToken);

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(session.AuthorizationUrl);
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record CompleteBankConnectionCommand(string Code, string State) : IRequest<Result>;

public sealed class CompleteBankConnectionCommandHandler : IRequestHandler<CompleteBankConnectionCommand, Result>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public CompleteBankConnectionCommandHandler(
        IBankAggregator aggregator,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IBankConnectionRepository connections,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _aggregator = aggregator;
        _accounts = accounts;
        _transactions = transactions;
        _connections = connections;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result> Handle(CompleteBankConnectionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var sync = await _aggregator.CompleteConnectionAsync(
            _tenantContext.TenantId,
            request.Code,
            request.State,
            cancellationToken);

        var connection = await _connections.GetByIdAsync(sync.ConnectionId, _tenantContext.TenantId, cancellationToken);
        if (connection is not null)
        {
            connection.MarkConnected(sync.ExternalSessionId ?? sync.ConnectionId.Value.ToString("N"));
            connection.MarkSynced(_clock.UtcNow);
        }

        await PersistSyncAsync(sync, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task PersistSyncAsync(Abstractions.Models.BankSyncResult sync, CancellationToken ct)
    {
        var createdAccounts = new List<BankAccount>();
        foreach (var account in sync.Accounts)
        {
            var ibanResult = Iban.Create(account.Iban);
            if (ibanResult.IsFailure)
                continue;

            var balance = Money.FromSigned(account.Balance, account.Currency);
            var entity = BankAccount.Create(
                _tenantContext.TenantId,
                sync.ConnectionId,
                ibanResult.Value,
                account.BankName,
                account.Currency,
                balance);
            entity.UpdateBalance(balance, _clock.UtcNow);
            await _accounts.AddAsync(entity, ct);
            createdAccounts.Add(entity);
        }

        var syncAccountIds = sync.Transactions.Select(t => t.BankAccountId).Distinct().ToList();
        var remap = new Dictionary<BankAccountId, BankAccountId>();
        if (createdAccounts.Count == 1)
        {
            foreach (var id in syncAccountIds)
                remap[id] = createdAccounts[0].Id;
        }
        else
        {
            for (var i = 0; i < Math.Min(syncAccountIds.Count, createdAccounts.Count); i++)
                remap[syncAccountIds[i]] = createdAccounts[i].Id;
        }

        foreach (var tx in sync.Transactions)
        {
            if (!remap.TryGetValue(tx.BankAccountId, out var accountId))
            {
                if (createdAccounts.Count == 0)
                    continue;
                accountId = createdAccounts[0].Id;
            }

            var amount = Money.FromSigned(tx.Amount, tx.Currency);
            var entity = BankTransaction.Create(
                _tenantContext.TenantId,
                accountId,
                amount,
                tx.Description,
                tx.BookedAt);
            await _transactions.AddAsync(entity, ct);
        }
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record SyncBankAccountCommand(Guid BankAccountId) : IRequest<Result>;

public sealed class SyncBankAccountCommandHandler : IRequestHandler<SyncBankAccountCommand, Result>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public SyncBankAccountCommandHandler(
        IBankAggregator aggregator,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _aggregator = aggregator;
        _accounts = accounts;
        _transactions = transactions;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result> Handle(SyncBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var account = await _accounts.GetByIdAsync(
            BankAccountId.From(request.BankAccountId),
            _tenantContext.TenantId,
            cancellationToken);

        if (account is null)
            return Result.Failure(ApplicationErrors.BankAccount.NotFound);

        var sync = await _aggregator.SyncAsync(account.BankConnectionId, cancellationToken);

        foreach (var syncedAccount in sync.Accounts)
        {
            if (!string.Equals(syncedAccount.Iban, account.Iban.Value, StringComparison.OrdinalIgnoreCase))
                continue;

            account.UpdateBalance(Money.FromSigned(syncedAccount.Balance, syncedAccount.Currency), _clock.UtcNow);
        }

        foreach (var tx in sync.Transactions.Where(t => t.BankAccountId == account.Id))
        {
            var entity = BankTransaction.Create(
                _tenantContext.TenantId,
                account.Id,
                Money.FromSigned(tx.Amount, tx.Currency),
                tx.Description,
                tx.BookedAt);
            await _transactions.AddAsync(entity, cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ViewTransactions)]
public sealed record ListBankAccountsQuery : IRequest<Result<IReadOnlyList<BankAccountDto>>>;

public sealed class ListBankAccountsQueryHandler : IRequestHandler<ListBankAccountsQuery, Result<IReadOnlyList<BankAccountDto>>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;

    public ListBankAccountsQueryHandler(IBankAccountRepository accounts, ITenantContext tenantContext)
    {
        _accounts = accounts;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<BankAccountDto>>> Handle(ListBankAccountsQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<BankAccountDto>>(ApplicationErrors.Common.TenantRequired);

        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = accounts.Select(a => new BankAccountDto(
            a.Id.Value,
            a.Iban.Value,
            a.BankName,
            a.Currency.ToString(),
            a.Balance.Amount,
            a.LastSyncedAt)).ToList();

        return Result.Success<IReadOnlyList<BankAccountDto>>(dtos);
    }
}

[RequirePermission(Permission.ViewTransactions)]
public sealed record ListTransactionsQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? AccountId = null,
    Guid? CategoryId = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 50) : IRequest<Result<PagedResult<BankTransactionDto>>>;

public sealed class ListTransactionsQueryHandler
    : IRequestHandler<ListTransactionsQuery, Result<PagedResult<BankTransactionDto>>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;

    public ListTransactionsQueryHandler(IBankTransactionRepository transactions, ITenantContext tenantContext)
    {
        _transactions = transactions;
        _tenantContext = tenantContext;
    }

    public async Task<Result<PagedResult<BankTransactionDto>>> Handle(
        ListTransactionsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<PagedResult<BankTransactionDto>>(ApplicationErrors.Common.TenantRequired);

        var filter = new BankTransactionFilter(
            request.From,
            request.To,
            request.AccountId is null ? null : BankAccountId.From(request.AccountId.Value),
            request.CategoryId is null ? null : CategoryId.From(request.CategoryId.Value),
            request.Search,
            request.Page,
            request.PageSize);

        var page = await _transactions.ListAsync(_tenantContext.TenantId, filter, cancellationToken);
        var items = page.Items.Select(t => new BankTransactionDto(
            t.Id.Value,
            t.BankAccountId.Value,
            t.Amount.Amount,
            t.Amount.Currency.ToString(),
            t.Description,
            t.BookedAt,
            t.CategoryId?.Value,
            t.IsCategorized,
            t.IsAnomaly)).ToList();

        return Result.Success(new PagedResult<BankTransactionDto>(items, page.Page, page.PageSize, page.TotalCount));
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record ReconnectBankAccountCommand(Guid BankAccountId) : IRequest<Result<string>>;

public sealed class ReconnectBankAccountCommandHandler : IRequestHandler<ReconnectBankAccountCommand, Result<string>>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;

    public ReconnectBankAccountCommandHandler(
        IBankAggregator aggregator,
        IBankAccountRepository accounts,
        ITenantContext tenantContext)
    {
        _aggregator = aggregator;
        _accounts = accounts;
        _tenantContext = tenantContext;
    }

    public async Task<Result<string>> Handle(ReconnectBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<string>(ApplicationErrors.Common.TenantRequired);

        var account = await _accounts.GetByIdAsync(
            BankAccountId.From(request.BankAccountId),
            _tenantContext.TenantId,
            cancellationToken);

        if (account is null)
            return Result.Failure<string>(ApplicationErrors.BankAccount.NotFound);

        var url = await _aggregator.GetReconnectUrlAsync(account.BankConnectionId, cancellationToken);
        return Result.Success(url);
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record ListBankConnectionsQuery : IRequest<Result<IReadOnlyList<BankConnectionDto>>>;

public sealed class ListBankConnectionsQueryHandler
    : IRequestHandler<ListBankConnectionsQuery, Result<IReadOnlyList<BankConnectionDto>>>
{
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;

    public ListBankConnectionsQueryHandler(IBankConnectionRepository connections, ITenantContext tenantContext)
    {
        _connections = connections;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<BankConnectionDto>>> Handle(
        ListBankConnectionsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<BankConnectionDto>>(ApplicationErrors.Common.TenantRequired);

        var items = await _connections.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = items.Select(c => new BankConnectionDto(
            c.Id.Value,
            c.Provider,
            c.Status.ToString(),
            c.ExternalConnectionId,
            c.CreatedAt,
            c.LastSyncedAt)).ToList();

        return Result.Success<IReadOnlyList<BankConnectionDto>>(dtos);
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record RevokeBankConnectionCommand(Guid ConnectionId) : IRequest<Result>;

public sealed class RevokeBankConnectionCommandHandler : IRequestHandler<RevokeBankConnectionCommand, Result>
{
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RevokeBankConnectionCommandHandler(
        IBankConnectionRepository connections,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _connections = connections;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(RevokeBankConnectionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var connection = await _connections.GetByIdAsync(
            BankConnectionId.From(request.ConnectionId),
            _tenantContext.TenantId,
            cancellationToken);

        if (connection is null)
            return Result.Failure(ApplicationErrors.BankAccount.NotFound);

        connection.MarkRevoked();
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>External banking provider webhook — no RequirePermission (anonymous caller).</summary>
public sealed record ProcessBankWebhookCommand(
    string Provider,
    string Payload,
    IReadOnlyDictionary<string, string> Headers) : IRequest<Result<BankWebhookResultDto>>;

public sealed class ProcessBankWebhookCommandHandler
    : IRequestHandler<ProcessBankWebhookCommand, Result<BankWebhookResultDto>>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IBankConnectionRepository _connections;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public ProcessBankWebhookCommandHandler(
        IBankAggregator aggregator,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IBankConnectionRepository connections,
        IClock clock,
        IUnitOfWork uow)
    {
        _aggregator = aggregator;
        _accounts = accounts;
        _transactions = transactions;
        _connections = connections;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<BankWebhookResultDto>> Handle(
        ProcessBankWebhookCommand request,
        CancellationToken cancellationToken)
    {
        var headers = request.Headers as IDictionary<string, string>
                      ?? new Dictionary<string, string>(request.Headers, StringComparer.OrdinalIgnoreCase);

        var processed = await _aggregator.ProcessWebhookAsync(
            request.Provider,
            request.Payload,
            headers,
            cancellationToken);

        if (!processed.Success
            || processed.ConnectionId is null
            || processed.TenantId is null
            || processed.Sync is null)
        {
            return Result.Success(new BankWebhookResultDto(0, processed.Message));
        }

        var tenantId = processed.TenantId.Value;
        var sync = processed.Sync;

        var connection = await _connections.GetByIdAsync(sync.ConnectionId, tenantId, cancellationToken);
        if (connection is not null)
            connection.MarkSynced(_clock.UtcNow);

        await PersistSyncAsync(tenantId, sync, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);

        return Result.Success(new BankWebhookResultDto(
            sync.Transactions.Count,
            string.IsNullOrWhiteSpace(processed.Message)
                ? $"Synced {sync.Transactions.Count} transaction(s)."
                : processed.Message));
    }

    private async Task PersistSyncAsync(
        TenantId tenantId,
        Abstractions.Models.BankSyncResult sync,
        CancellationToken ct)
    {
        var existingAccounts = (await _accounts.ListByTenantAsync(tenantId, ct)).ToList();
        var workingAccounts = existingAccounts
            .Where(a => a.BankConnectionId == sync.ConnectionId)
            .ToList();

        foreach (var syncedAccount in sync.Accounts)
        {
            var match = workingAccounts.FirstOrDefault(a =>
                            string.Equals(a.Iban.Value, syncedAccount.Iban, StringComparison.OrdinalIgnoreCase))
                        ?? existingAccounts.FirstOrDefault(a =>
                            string.Equals(a.Iban.Value, syncedAccount.Iban, StringComparison.OrdinalIgnoreCase));

            if (match is not null)
            {
                match.UpdateBalance(Money.FromSigned(syncedAccount.Balance, syncedAccount.Currency), _clock.UtcNow);
                if (!workingAccounts.Contains(match))
                    workingAccounts.Add(match);
                continue;
            }

            var ibanResult = Iban.Create(syncedAccount.Iban);
            if (ibanResult.IsFailure)
                continue;

            var balance = Money.FromSigned(syncedAccount.Balance, syncedAccount.Currency);
            var entity = BankAccount.Create(
                tenantId,
                sync.ConnectionId,
                ibanResult.Value,
                syncedAccount.BankName,
                syncedAccount.Currency,
                balance);
            entity.UpdateBalance(balance, _clock.UtcNow);
            await _accounts.AddAsync(entity, ct);
            workingAccounts.Add(entity);
        }

        var syncAccountIds = sync.Transactions.Select(t => t.BankAccountId).Distinct().ToList();
        var remap = new Dictionary<BankAccountId, BankAccountId>();
        if (workingAccounts.Count == 1)
        {
            foreach (var id in syncAccountIds)
                remap[id] = workingAccounts[0].Id;
        }
        else
        {
            for (var i = 0; i < Math.Min(syncAccountIds.Count, workingAccounts.Count); i++)
                remap[syncAccountIds[i]] = workingAccounts[i].Id;
        }

        foreach (var tx in sync.Transactions)
        {
            if (!remap.TryGetValue(tx.BankAccountId, out var accountId))
            {
                if (workingAccounts.Count == 0)
                    continue;
                accountId = workingAccounts[0].Id;
            }

            await _transactions.AddAsync(
                BankTransaction.Create(
                    tenantId,
                    accountId,
                    Money.FromSigned(tx.Amount, tx.Currency),
                    tx.Description,
                    tx.BookedAt),
                ct);
        }
    }
}
