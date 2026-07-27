using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Dashboard;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public sealed class GetExecutiveDashboardQueryHandlerTests
{
    private readonly IBankAccountRepository _accounts = Substitute.For<IBankAccountRepository>();
    private readonly IBankTransactionRepository _transactions = Substitute.For<IBankTransactionRepository>();
    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly ICashFlowForecastRepository _forecasts = Substitute.For<ICashFlowForecastRepository>();
    private readonly ICategoryRepository _categories = Substitute.For<ICategoryRepository>();
    private readonly IFxRateProvider _fx = Substitute.For<IFxRateProvider>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly TenantId _tenantId = TenantId.New();
    private readonly DateOnly _today = new(2026, 7, 27);

    private GetExecutiveDashboardQueryHandler CreateSut() =>
        new(_accounts, _transactions, _invoices, _forecasts, _categories, _fx, _tenantContext, _clock);

    public GetExecutiveDashboardQueryHandlerTests()
    {
        _clock.Today.Returns(_today);
        _clock.UtcNow.Returns(new DateTimeOffset(2026, 7, 27, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Handle_WhenNoTenant_ReturnsTenantRequired()
    {
        _tenantContext.HasTenant.Returns(false);

        var result = await CreateSut().Handle(new GetExecutiveDashboardQuery(), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Common.TenantRequired);
    }

    [Fact]
    public async Task Handle_WhenHappyPath_ReturnsExecutiveKpis()
    {
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);

        var account = BankAccount.Create(
            _tenantId,
            BankConnectionId.New(),
            Iban.Create("PT50000201231234567890154").Value,
            "Demo Bank",
            Currency.EUR,
            Money.FromSigned(90_000m, Currency.EUR));

        _accounts.ListByTenantAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns(new List<BankAccount> { account });

        var category = Category.Create(_tenantId, "Renda").Value;
        _categories.ListByTenantAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns(new List<Category> { category });

        var accountId = account.Id;
        var outflow = BankTransaction.Create(
            _tenantId,
            accountId,
            Money.FromSigned(-3_000m, Currency.EUR),
            "Rent",
            new DateTimeOffset(2026, 7, 10, 0, 0, 0, TimeSpan.Zero));
        outflow.Categorize(category.Id);

        var inflow = BankTransaction.Create(
            _tenantId,
            accountId,
            Money.FromSigned(5_000m, Currency.EUR),
            "Sales",
            new DateTimeOffset(2026, 7, 15, 0, 0, 0, TimeSpan.Zero));

        _transactions.ListByPeriodAsync(
                _tenantId,
                _today.AddDays(-90),
                _today,
                Arg.Any<CancellationToken>())
            .Returns(new List<BankTransaction> { outflow, inflow });

        var payable = Invoice.CreateFromExtraction(
            _tenantId,
            SupplierId.New(),
            Money.FromSigned(1_200m, Currency.EUR),
            _today.AddDays(7));
        payable.Approve();

        _invoices.GetAccountsPayableAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns(new List<Invoice> { payable });
        _invoices.GetPendingReviewAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<Invoice>());

        var forecast = CashFlowForecast.Create(
            _tenantId,
            30,
            Money.FromSigned(85_000m, Currency.EUR),
            ConfidenceScore.Create(80).Value);
        _forecasts.GetLatestAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns(forecast);

        var result = await CreateSut().Handle(new GetExecutiveDashboardQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.TotalBalance.Should().Be(90_000m);
        dto.Currency.Should().Be("EUR");
        dto.ConvertedTotalEur.Should().Be(90_000m);
        dto.Inflows30Days.Should().Be(5_000m);
        dto.Outflows30Days.Should().Be(3_000m);
        dto.NetCashFlow30Days.Should().Be(2_000m);
        dto.MonthlyBurn.Should().BeApproximately(3_000m / 90m * 30m, 0.01m);
        dto.ForecastProjectedBalance.Should().Be(85_000m);
        dto.PendingPayablesTotal.Should().Be(1_200m);
        dto.TopExpenseCategories.Should().ContainSingle(c => c.Name == "Renda" && c.Amount == 3_000m);
        dto.GeneratedAt.Should().Be(_clock.UtcNow);
        dto.RunwayDays.Should().BeGreaterThan(0);
    }
}
