using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Features.Insights;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Fincheck.Application.Tests;

public sealed class V2InsightHandlersTests
{
    [Fact]
    public async Task GenerateRecommendations_persists_insight()
    {
        var tenantId = TenantId.New();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.TenantId.Returns(tenantId);

        var ai = Substitute.For<IAiInsightGenerator>();
        ai.GenerateRecommendationsAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns([new ActionRecommendation("Deploy idle cash", "Too much cash", "Medium")]);

        var insights = Substitute.For<IAiInsightRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var clock = Substitute.For<IClock>();
        clock.Today.Returns(DateOnly.FromDateTime(DateTime.UtcNow));

        var handler = new GenerateRecommendationsCommandHandler(ai, insights, tenant, clock, uow);
        var result = await handler.Handle(new GenerateRecommendationsCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await insights.Received(1).AddAsync(Arg.Is<AiInsight>(i => i.Type == AiInsightType.Recommendation), Arg.Any<CancellationToken>());
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Invoice_ReconcileWith_sets_match_and_marks_paid()
    {
        var supplier = Supplier.Create(TenantId.New(), "Demo Lda").Value;
        var invoice = Invoice.CreateFromExtraction(
            supplier.TenantId,
            supplier.Id,
            Money.FromSigned(100m, Currency.EUR),
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)));
        invoice.Approve();

        var txId = BankTransactionId.New();
        var result = invoice.ReconcileWith(txId);

        result.IsSuccess.Should().BeTrue();
        invoice.MatchedBankTransactionId.Should().Be(txId);
        invoice.Status.Should().Be(InvoiceStatus.Paid);
    }
}
