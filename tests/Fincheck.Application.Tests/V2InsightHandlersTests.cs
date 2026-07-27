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
    public async Task GenerateNegotiationSuggestions_persists_each_suggestion()
    {
        var tenantId = TenantId.New();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.TenantId.Returns(tenantId);

        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddDays(-90);
        var supplierId = SupplierId.New();

        var ai = Substitute.For<IAiInsightGenerator>();
        ai.SuggestNegotiationsAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns([
                new NegotiationSuggestionResult(
                    supplierId,
                    "EDP Comercial",
                    8400m,
                    Currency.EUR,
                    "Gastaste €8400 com EDP Comercial — há margem para renegociar.",
                    12m,
                    start,
                    end),
                new NegotiationSuggestionResult(
                    null,
                    "NOS Comunicações",
                    2100m,
                    Currency.EUR,
                    "Gastaste €2100 com NOS — há margem para renegociar.",
                    8m,
                    start,
                    end)
            ]);

        var insights = Substitute.For<IAiInsightRepository>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new GenerateNegotiationSuggestionsCommandHandler(ai, insights, tenant, uow);
        var result = await handler.Handle(new GenerateNegotiationSuggestionsCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(2);
        await insights.Received(2).AddAsync(
            Arg.Is<AiInsight>(i => i.Type == AiInsightType.NegotiationSuggestion),
            Arg.Any<CancellationToken>());
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateNegotiationSuggestions_returns_zero_when_empty()
    {
        var tenantId = TenantId.New();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.TenantId.Returns(tenantId);

        var ai = Substitute.For<IAiInsightGenerator>();
        ai.SuggestNegotiationsAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<NegotiationSuggestionResult>());

        var insights = Substitute.For<IAiInsightRepository>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new GenerateNegotiationSuggestionsCommandHandler(ai, insights, tenant, uow);
        var result = await handler.Handle(new GenerateNegotiationSuggestionsCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(0);
        await insights.DidNotReceive().AddAsync(Arg.Any<AiInsight>(), Arg.Any<CancellationToken>());
        await uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Invoice_ReconcileWith_sets_match_and_marks_paid()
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
