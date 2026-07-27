using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Features.Banking;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class ProcessBankWebhookHandlerTests
{
    private readonly IBankAggregator _aggregator = Substitute.For<IBankAggregator>();
    private readonly IBankAccountRepository _accounts = Substitute.For<IBankAccountRepository>();
    private readonly IBankTransactionRepository _transactions = Substitute.For<IBankTransactionRepository>();
    private readonly IBankConnectionRepository _connections = Substitute.For<IBankConnectionRepository>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private ProcessBankWebhookCommandHandler CreateSut() =>
        new(_aggregator, _accounts, _transactions, _connections, _clock, _uow);

    [Fact]
    public async Task Handle_WhenAggregatorSucceeds_PersistsAndReturnsSyncedCount()
    {
        var connectionId = BankConnectionId.New();
        var accountId = BankAccountId.New();
        var now = DateTimeOffset.UtcNow;
        var headers = new Dictionary<string, string> { ["X-Webhook-Secret"] = "secret" };
        var payload = """{"connectionId":"00000000-0000-0000-0000-000000000001","event":"transactions.updated"}""";

        _clock.UtcNow.Returns(now);
        _accounts.ListByTenantAsync(_tenantId, Arg.Any<CancellationToken>()).Returns([]);
        _connections.GetByIdAsync(connectionId, _tenantId, Arg.Any<CancellationToken>())
            .Returns(BankConnection.CreatePending(_tenantId, "Demo"));

        var sync = new BankSyncResult(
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
                    now.AddDays(-1)),
                new SyncedTransaction(
                    "ext-tx-2",
                    accountId,
                    100m,
                    Currency.EUR,
                    "Refund",
                    now.AddDays(-2))
            ]);

        _aggregator.ProcessWebhookAsync(
                "demo",
                payload,
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<CancellationToken>())
            .Returns(new BankWebhookProcessResult(
                connectionId,
                _tenantId,
                sync.Transactions.Count,
                "ok",
                Success: true,
                Sync: sync));

        var result = await CreateSut().Handle(
            new ProcessBankWebhookCommand("demo", payload, headers),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Synced.Should().Be(2);
        result.Value.Message.Should().Be("ok");
        await _accounts.Received(1).AddAsync(Arg.Any<Domain.Entities.BankAccount>(), Arg.Any<CancellationToken>());
        await _transactions.Received(2).AddAsync(Arg.Any<Domain.Entities.BankTransaction>(), Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenAggregatorSoftFails_ReturnsZeroWithoutPersisting()
    {
        var headers = new Dictionary<string, string>();
        var payload = "{ bad";

        _aggregator.ProcessWebhookAsync(
                "enablebanking",
                payload,
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<CancellationToken>())
            .Returns(new BankWebhookProcessResult(
                null,
                null,
                0,
                "Invalid JSON webhook payload.",
                Success: false));

        var result = await CreateSut().Handle(
            new ProcessBankWebhookCommand("enablebanking", payload, headers),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Synced.Should().Be(0);
        result.Value.Message.Should().Be("Invalid JSON webhook payload.");
        await _accounts.DidNotReceive().AddAsync(Arg.Any<Domain.Entities.BankAccount>(), Arg.Any<CancellationToken>());
        await _transactions.DidNotReceive().AddAsync(Arg.Any<Domain.Entities.BankTransaction>(), Arg.Any<CancellationToken>());
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
