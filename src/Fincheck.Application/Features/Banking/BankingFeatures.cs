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

    private Task PersistSyncAsync(Abstractions.Models.BankSyncResult sync, CancellationToken ct) =>
        BankSyncPersistence.PersistAsync(
            _tenantContext.TenantId,
            sync,
            _accounts,
            _transactions,
            _clock,
            ct);
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record SyncBankAccountCommand(Guid BankAccountId) : IRequest<Result>;

public sealed class SyncBankAccountCommandHandler : IRequestHandler<SyncBankAccountCommand, Result>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;
    private readonly IPlanGate _planGate;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public SyncBankAccountCommandHandler(
        IBankAggregator aggregator,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        ITenantContext tenantContext,
        IPlanGate planGate,
        IClock clock,
        IUnitOfWork uow)
    {
        _aggregator = aggregator;
        _accounts = accounts;
        _transactions = transactions;
        _tenantContext = tenantContext;
        _planGate = planGate;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result> Handle(SyncBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var gate = await _planGate.EnsureActiveAsync(cancellationToken);
        if (gate.IsFailure)
            return gate;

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

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record SyncBankConnectionCommand(Guid ConnectionId) : IRequest<Result>;

/// <summary>Background job entry — tenant must already be set on ITenantContext.</summary>
public sealed record SystemSyncBankConnectionCommand(Guid ConnectionId) : IRequest<Result>;

public sealed class SyncBankConnectionCommandHandler
    : IRequestHandler<SyncBankConnectionCommand, Result>,
      IRequestHandler<SystemSyncBankConnectionCommand, Result>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;
    private readonly IPlanGate _planGate;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public SyncBankConnectionCommandHandler(
        IBankAggregator aggregator,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IBankConnectionRepository connections,
        ITenantContext tenantContext,
        IPlanGate planGate,
        IClock clock,
        IUnitOfWork uow)
    {
        _aggregator = aggregator;
        _accounts = accounts;
        _transactions = transactions;
        _connections = connections;
        _tenantContext = tenantContext;
        _planGate = planGate;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result> Handle(SyncBankConnectionCommand request, CancellationToken cancellationToken)
    {
        var gate = await _planGate.EnsureActiveAsync(cancellationToken);
        if (gate.IsFailure)
            return gate;

        return await SyncAsync(request.ConnectionId, cancellationToken);
    }

    public Task<Result> Handle(SystemSyncBankConnectionCommand request, CancellationToken cancellationToken) =>
        SyncAsync(request.ConnectionId, cancellationToken);

    private async Task<Result> SyncAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var connection = await _connections.GetByIdAsync(
            BankConnectionId.From(connectionId),
            _tenantContext.TenantId,
            cancellationToken);
        if (connection is null)
            return Result.Failure(ApplicationErrors.BankAccount.NotFound);

        if (connection.Status is BankConnectionStatus.Revoked)
            return Result.Failure(Error.Conflict("Banking.ConnectionRevoked", "Ligação bancária revogada."));

        var sync = await _aggregator.SyncAsync(connection.Id, cancellationToken);
        if (sync.RequiresReauth)
        {
            connection.MarkRequiresReauth();
            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Failure(Error.Conflict(
                "Banking.RequiresReauth",
                "O consentimento bancário expirou. Reconecte a conta."));
        }

        if (!string.IsNullOrWhiteSpace(sync.ExternalSessionId))
            connection.SetExternalConnectionId(sync.ExternalSessionId);

        connection.MarkSynced(_clock.UtcNow);
        if (connection.Status is BankConnectionStatus.RequiresReauth or BankConnectionStatus.Expired or BankConnectionStatus.Error)
            connection.MarkConnected(sync.ExternalSessionId ?? connection.ExternalConnectionId ?? connection.Id.Value.ToString("N"));

        await BankSyncPersistence.PersistAsync(
            _tenantContext.TenantId,
            sync,
            _accounts,
            _transactions,
            _clock,
            cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record ReconnectBankConnectionCommand(Guid ConnectionId) : IRequest<Result<string>>;

public sealed class ReconnectBankConnectionCommandHandler
    : IRequestHandler<ReconnectBankConnectionCommand, Result<string>>
{
    private readonly IBankAggregator _aggregator;
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;

    public ReconnectBankConnectionCommandHandler(
        IBankAggregator aggregator,
        IBankConnectionRepository connections,
        ITenantContext tenantContext)
    {
        _aggregator = aggregator;
        _connections = connections;
        _tenantContext = tenantContext;
    }

    public async Task<Result<string>> Handle(ReconnectBankConnectionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<string>(ApplicationErrors.Common.TenantRequired);

        var connection = await _connections.GetByIdAsync(
            BankConnectionId.From(request.ConnectionId),
            _tenantContext.TenantId,
            cancellationToken);
        if (connection is null)
            return Result.Failure<string>(ApplicationErrors.BankAccount.NotFound);

        var url = await _aggregator.GetReconnectUrlAsync(connection.Id, cancellationToken);
        return Result.Success(url);
    }
}

[RequirePermission(Permission.ViewTransactions)]
public sealed record ListBankAccountsQuery : IRequest<Result<IReadOnlyList<BankAccountDto>>>;

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record CreateManualBankAccountCommand(
    string BankName,
    string Iban,
    string Currency = "EUR",
    decimal OpeningBalance = 0m,
    string? Swift = null) : IRequest<Result<Guid>>;

public sealed class CreateManualBankAccountCommandHandler
    : IRequestHandler<CreateManualBankAccountCommand, Result<Guid>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public CreateManualBankAccountCommandHandler(
        IBankAccountRepository accounts,
        IBankConnectionRepository connections,
        ITenantContext tenantContext,
        IUnitOfWork uow,
        IClock clock)
    {
        _accounts = accounts;
        _connections = connections;
        _tenantContext = tenantContext;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(CreateManualBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.BankName))
            return Result.Failure<Guid>(Error.Validation("Banking.BankNameRequired", "Indique o nome do banco."));

        var ibanResult = Iban.Create(request.Iban);
        if (ibanResult.IsFailure)
            return Result.Failure<Guid>(ibanResult.Error);

        var swiftResult = SwiftCode.CreateOptional(request.Swift);
        if (swiftResult.IsFailure)
            return Result.Failure<Guid>(swiftResult.Error);

        if (!Enum.TryParse<Currency>(request.Currency, true, out var currency))
            currency = Currency.EUR;

        var existing = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        if (existing.Any(a => a.Iban.Value.Equals(ibanResult.Value.Value, StringComparison.OrdinalIgnoreCase)))
            return Result.Failure<Guid>(Error.Conflict("Banking.IbanExists", "Já existe uma conta com este IBAN."));

        var connection = BankConnection.CreatePending(_tenantContext.TenantId, "Manual");
        connection.MarkConnected($"manual-{Guid.NewGuid():N}");
        connection.MarkSynced(_clock.UtcNow);
        await _connections.AddAsync(connection, cancellationToken);

        var balance = Money.FromSigned(request.OpeningBalance, currency);
        var account = BankAccount.Create(
            _tenantContext.TenantId,
            connection.Id,
            ibanResult.Value,
            request.BankName.Trim(),
            currency,
            balance,
            swiftResult.Value);
        account.UpdateBalance(balance, _clock.UtcNow);
        await _accounts.AddAsync(account, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);

        return Result.Success(account.Id.Value);
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record UpdateBankAccountCommand(
    Guid AccountId,
    string BankName,
    string Iban,
    decimal Balance,
    string? Swift = null) : IRequest<Result>;

public sealed class UpdateBankAccountCommandHandler : IRequestHandler<UpdateBankAccountCommand, Result>
{
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UpdateBankAccountCommandHandler(
        IBankAccountRepository accounts,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _accounts = accounts;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(UpdateBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.BankName))
            return Result.Failure(Error.Validation("Banking.BankNameRequired", "Indique o nome do banco."));

        var ibanResult = Iban.Create(request.Iban);
        if (ibanResult.IsFailure)
            return Result.Failure(ibanResult.Error);

        var swiftResult = SwiftCode.CreateOptional(request.Swift);
        if (swiftResult.IsFailure)
            return Result.Failure(swiftResult.Error);

        var account = await _accounts.GetByIdAsync(
            BankAccountId.From(request.AccountId),
            _tenantContext.TenantId,
            cancellationToken);
        if (account is null)
            return Result.Failure(ApplicationErrors.BankAccount.NotFound);

        var others = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        if (others.Any(a =>
                a.Id.Value != request.AccountId
                && a.Iban.Value.Equals(ibanResult.Value.Value, StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Failure(Error.Conflict("Banking.IbanExists", "Já existe uma conta com este IBAN."));
        }

        account.UpdateDetails(request.BankName, ibanResult.Value, request.Balance);
        account.SetSwift(swiftResult.Value);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record DeleteBankAccountCommand(Guid AccountId) : IRequest<Result>;

public sealed class DeleteBankAccountCommandHandler : IRequestHandler<DeleteBankAccountCommand, Result>
{
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public DeleteBankAccountCommandHandler(
        IBankAccountRepository accounts,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _accounts = accounts;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(DeleteBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var account = await _accounts.GetByIdAsync(
            BankAccountId.From(request.AccountId),
            _tenantContext.TenantId,
            cancellationToken);
        if (account is null)
            return Result.Failure(ApplicationErrors.BankAccount.NotFound);

        await _accounts.DeleteAsync(account.Id, _tenantContext.TenantId, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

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
            a.LastSyncedAt,
            a.Swift?.Value)).ToList();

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
    bool AnomaliesOnly = false,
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
            request.AnomaliesOnly ? true : null,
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

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record AdjustBankTransactionCommand(
    Guid TransactionId,
    decimal Amount,
    string Description,
    DateTime BookedAt,
    bool ClearAnomaly = true) : IRequest<Result>;

public sealed class AdjustBankTransactionCommandHandler : IRequestHandler<AdjustBankTransactionCommand, Result>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly IActionAuditWriter _audit;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public AdjustBankTransactionCommandHandler(
        IBankTransactionRepository transactions,
        IActionAuditWriter audit,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _audit = audit;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(AdjustBankTransactionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.Description))
            return Result.Failure(Error.Validation("Banking.DescriptionRequired", "Indique a descrição da movimentação."));

        var transaction = await _transactions.GetByIdAsync(
            BankTransactionId.From(request.TransactionId),
            _tenantContext.TenantId,
            cancellationToken);
        if (transaction is null)
            return Result.Failure(ApplicationErrors.BankTransaction.NotFound);

        var money = Money.FromSigned(request.Amount, transaction.Amount.Currency);
        var bookedAt = new DateTimeOffset(
            DateTime.SpecifyKind(request.BookedAt.Date, DateTimeKind.Utc),
            TimeSpan.Zero);

        var before = $"{transaction.Amount.Amount:0.00}|{transaction.Description}|{transaction.BookedAt:O}";
        transaction.CorrectImportedValues(money, request.Description, bookedAt, request.ClearAnomaly);
        await _uow.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "AdjustBankTransaction",
            request.TransactionId.ToString(),
            $"Corrected {before} → {money.Amount:0.00}|{transaction.Description}|{bookedAt:O}",
            Permission.CategorizeTransactions,
            cancellationToken);

        return Result.Success();
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record ClearTransactionAnomalyCommand(Guid TransactionId) : IRequest<Result>;

public sealed class ClearTransactionAnomalyCommandHandler : IRequestHandler<ClearTransactionAnomalyCommand, Result>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly IActionAuditWriter _audit;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ClearTransactionAnomalyCommandHandler(
        IBankTransactionRepository transactions,
        IActionAuditWriter audit,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _audit = audit;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(ClearTransactionAnomalyCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var transaction = await _transactions.GetByIdAsync(
            BankTransactionId.From(request.TransactionId),
            _tenantContext.TenantId,
            cancellationToken);
        if (transaction is null)
            return Result.Failure(ApplicationErrors.BankTransaction.NotFound);

        if (!transaction.IsAnomaly)
            return Result.Success();

        transaction.MarkAnomaly(false);
        await _uow.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "ClearTransactionAnomaly",
            request.TransactionId.ToString(),
            "Anomaly flag cleared without value change",
            Permission.CategorizeTransactions,
            cancellationToken);

        return Result.Success();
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

    private Task PersistSyncAsync(
        TenantId tenantId,
        Abstractions.Models.BankSyncResult sync,
        CancellationToken ct) =>
        BankSyncPersistence.PersistAsync(tenantId, sync, _accounts, _transactions, _clock, ct);
}
