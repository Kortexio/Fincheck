using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Push;
using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class RegisterPushSubscriptionHandlerTests
{
    private readonly IPushSubscriptionRepository _subscriptions = Substitute.For<IPushSubscriptionRepository>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private RegisterPushSubscriptionCommandHandler CreateSut() =>
        new(_subscriptions, _tenantContext, _currentUser, _uow);

    public RegisterPushSubscriptionHandlerTests()
    {
        _currentUser.ExternalId.Returns(new ExternalUserId("user-ext-1"));
    }

    [Fact]
    public async Task Handle_WhenValid_RegistersSubscriptionAndSaves()
    {
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _subscriptions.GetByEndpointAsync(_tenantId, "https://push.example/abc", Arg.Any<CancellationToken>())
            .Returns((PushSubscription?)null);

        var result = await CreateSut().Handle(
            new RegisterPushSubscriptionCommand(
                "https://push.example/abc",
                "p256dh-key",
                "auth-key"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _subscriptions.Received(1).AddAsync(
            Arg.Is<PushSubscription>(s =>
                s.TenantId == _tenantId
                && s.Endpoint == "https://push.example/abc"
                && s.P256dh == "p256dh-key"
                && s.Auth == "auth-key"
                && s.UserExternalId == "user-ext-1"),
            Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenNoTenant_ReturnsTenantRequired()
    {
        _tenantContext.HasTenant.Returns(false);

        var result = await CreateSut().Handle(
            new RegisterPushSubscriptionCommand("https://push.example/abc", "k", "a"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Common.TenantRequired);
        await _subscriptions.DidNotReceive().AddAsync(Arg.Any<PushSubscription>(), Arg.Any<CancellationToken>());
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
