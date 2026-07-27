using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Banking;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class CompleteBankConnectionHandlerTests
{
    private readonly IBankAggregator _aggregator = Substitute.For<IBankAggregator>();
    private readonly IBankAccountRepository _accounts = Substitute.For<IBankAccountRepository>();
    private readonly IBankTransactionRepository _transactions = Substitute.For<IBankTransactionRepository>();
    private readonly IBankConnectionRepository _connections = Substitute.For<IBankConnectionRepository>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private CompleteBankConnectionCommandHandler CreateSut() =>
        new(_aggregator, _accounts, _transactions, _connections, _tenantContext, _clock, _uow);

    [Fact]
    public async Task Handle_WhenSyncSucceeds_PersistsAccountsAndTransactions()
    {
        var connectionId = BankConnectionId.New();
        var accountId = BankAccountId.New();
        var now = DateTimeOffset.UtcNow;

        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _clock.UtcNow.Returns(now);

        _aggregator.CompleteConnectionAsync(_tenantId, "code", "state", Arg.Any<CancellationToken>())
            .Returns(new BankSyncResult(
                connectionId,
                [
                    new SyncedAccount(
                        "ext-acc-1",
                        "PT50000201231234567890154",
                        "Demo Bank",
                        Currency.EUR,
                        1000m)
                ],
                [
                    new SyncedTransaction(
                        "ext-tx-1",
                        accountId,
                        -25.50m,
                        Currency.EUR,
                        "Coffee",
                        now.AddDays(-1))
                ]));

        _connections.GetByIdAsync(connectionId, _tenantId, Arg.Any<CancellationToken>())
            .Returns((BankConnection?)null);

        var result = await CreateSut().Handle(
            new CompleteBankConnectionCommand("code", "state"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _accounts.Received(1).AddAsync(Arg.Any<Domain.Entities.BankAccount>(), Arg.Any<CancellationToken>());
        await _transactions.Received(1).AddAsync(Arg.Any<Domain.Entities.BankTransaction>(), Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenNoTenant_ReturnsTenantRequired()
    {
        _tenantContext.HasTenant.Returns(false);

        var result = await CreateSut().Handle(
            new CompleteBankConnectionCommand("code", "state"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Common.TenantRequired);
        await _aggregator.DidNotReceive().CompleteConnectionAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_UsesTenantIdFromContext_ForConnectionLookup()
    {
        var connectionId = BankConnectionId.New();
        var otherTenant = TenantId.New();

        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _clock.UtcNow.Returns(DateTimeOffset.UtcNow);

        _aggregator.CompleteConnectionAsync(_tenantId, "c", "s", Arg.Any<CancellationToken>())
            .Returns(new BankSyncResult(connectionId, [], []));

        _connections.GetByIdAsync(connectionId, _tenantId, Arg.Any<CancellationToken>())
            .Returns((BankConnection?)null);

        await CreateSut().Handle(new CompleteBankConnectionCommand("c", "s"), CancellationToken.None);

        await _connections.Received(1).GetByIdAsync(connectionId, _tenantId, Arg.Any<CancellationToken>());
        await _connections.DidNotReceive().GetByIdAsync(connectionId, otherTenant, Arg.Any<CancellationToken>());
        await _aggregator.Received(1).CompleteConnectionAsync(
            _tenantId, "c", "s", Arg.Any<CancellationToken>());
    }
}
