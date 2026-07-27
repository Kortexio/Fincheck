using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Behaviors;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Invoices;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using FluentAssertions;
using MediatR;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class AuthorizationBehaviorTests
{
    private readonly IAuthorizationService _authorization = Substitute.For<IAuthorizationService>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IMembershipResolver _membershipResolver = Substitute.For<IMembershipResolver>();
    private readonly IAccessAuditLogRepository _auditLogs = Substitute.For<IAccessAuditLogRepository>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private AuthorizationBehavior<ApproveInvoiceCommand, Result> CreateSut() =>
        new(_authorization, _tenantContext, _currentUser, _membershipResolver, _auditLogs, _clock, _uow);

    [Fact]
    public async Task Handle_WhenDenied_ReturnsForbiddenAndWritesAudit()
    {
        var externalId = new ExternalUserId(Guid.NewGuid().ToString("N"));
        var membership = Membership.Invite(
            _tenantId,
            externalId,
            Email.Create("viewer@fincheck.local").Value,
            RoleId.New());
        membership.Activate();

        _currentUser.IsAuthenticated.Returns(true);
        _currentUser.ExternalId.Returns(externalId);
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _clock.UtcNow.Returns(DateTimeOffset.UtcNow);

        _authorization.EvaluateAsync(Arg.Any<AccessRequest>(), Arg.Any<CancellationToken>())
            .Returns(new AuthorizationDecision(false, "role-rbac-v1", "Role lacks permission."));

        _membershipResolver.ResolveAsync(externalId, _tenantId, Arg.Any<CancellationToken>())
            .Returns(membership);

        var nextCalled = false;
        RequestHandlerDelegate<Result> next = () =>
        {
            nextCalled = true;
            return Task.FromResult(Result.Success());
        };

        var result = await CreateSut().Handle(
            new ApproveInvoiceCommand(Guid.NewGuid()),
            next,
            CancellationToken.None);

        nextCalled.Should().BeFalse();
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Common.Forbidden);
        await _auditLogs.Received(1).AddAsync(
            Arg.Is<AccessAuditLog>(l => l.Action == "Deny" && l.Permission == Permission.ApproveInvoices),
            Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenPermitted_CallsNextAndAuditsPermit()
    {
        var externalId = new ExternalUserId(Guid.NewGuid().ToString("N"));
        var membership = Membership.Invite(
            _tenantId,
            externalId,
            Email.Create("owner@fincheck.local").Value,
            RoleId.New());
        membership.Activate();

        _currentUser.IsAuthenticated.Returns(true);
        _currentUser.ExternalId.Returns(externalId);
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _clock.UtcNow.Returns(DateTimeOffset.UtcNow);

        _authorization.EvaluateAsync(Arg.Any<AccessRequest>(), Arg.Any<CancellationToken>())
            .Returns(new AuthorizationDecision(true, "role-rbac-v1", "Permitted."));

        _membershipResolver.ResolveAsync(externalId, _tenantId, Arg.Any<CancellationToken>())
            .Returns(membership);

        var nextCalled = false;
        RequestHandlerDelegate<Result> next = () =>
        {
            nextCalled = true;
            return Task.FromResult(Result.Success());
        };

        var result = await CreateSut().Handle(
            new ApproveInvoiceCommand(Guid.NewGuid()),
            next,
            CancellationToken.None);

        nextCalled.Should().BeTrue();
        result.IsSuccess.Should().BeTrue();
        await _auditLogs.Received(1).AddAsync(
            Arg.Is<AccessAuditLog>(l => l.Action == "Permit"),
            Arg.Any<CancellationToken>());
    }
}
