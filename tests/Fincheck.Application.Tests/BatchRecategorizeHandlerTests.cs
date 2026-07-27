using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Categories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class BatchRecategorizeHandlerTests
{
    private readonly IBankTransactionRepository _transactions = Substitute.For<IBankTransactionRepository>();
    private readonly ICategoryRepository _categories = Substitute.For<ICategoryRepository>();
    private readonly ICategorizationRuleRepository _rules = Substitute.For<ICategorizationRuleRepository>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private BatchRecategorizeCommandHandler CreateSut() =>
        new(_transactions, _categories, _rules, _tenantContext, _uow);

    [Fact]
    public async Task Handle_RecategorizesMatchingTransactions_AndStoresHintRule()
    {
        var category = Category.Create(_tenantId, "Groceries").Value;
        var tx1 = BankTransaction.Create(
            _tenantId,
            BankAccountId.New(),
            Money.FromSigned(-25m, Currency.EUR),
            "Continente Cascais",
            DateTimeOffset.UtcNow);
        var tx2 = BankTransaction.Create(
            _tenantId,
            BankAccountId.New(),
            Money.FromSigned(-12m, Currency.EUR),
            "Continente Online",
            DateTimeOffset.UtcNow.AddHours(-1));

        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _categories.GetByIdAsync(category.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(category);
        _transactions.ListByIdsAsync(_tenantId, Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([tx1, tx2]);
        _rules.ListEnabledAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns([]);

        var result = await CreateSut().Handle(
            new BatchRecategorizeCommand([tx1.Id.Value, tx2.Id.Value], category.Id.Value),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(2);
        tx1.IsCategorized.Should().BeTrue();
        tx1.CategoryId.Should().Be(category.Id);
        tx2.CategoryId.Should().Be(category.Id);
        await _rules.Received(1).AddAsync(
            Arg.Is<CategorizationRule>(r =>
                r.MatchPattern.Equals("Continente", StringComparison.OrdinalIgnoreCase)
                && r.CategoryId == category.Id
                && r.Priority >= 10),
            Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenCategoryMissing_ReturnsNotFound()
    {
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _categories.GetByIdAsync(Arg.Any<CategoryId>(), _tenantId, Arg.Any<CancellationToken>())
            .Returns((Category?)null);

        var result = await CreateSut().Handle(
            new BatchRecategorizeCommand([Guid.NewGuid()], Guid.NewGuid()),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Category.NotFound);
    }
}

public class CategorizationRuleMatchingTests
{
    [Fact]
    public void Matches_IsCaseInsensitiveSubstring()
    {
        var tenantId = TenantId.New();
        var categoryId = CategoryId.New();
        var rule = CategorizationRule.Create(tenantId, "Continente", "continente", categoryId, priority: 5);

        rule.Matches("COMPRA CONTINENTE CASCAIS").Should().BeTrue();
        rule.Matches("pingo doce").Should().BeFalse();
        rule.Matches("").Should().BeFalse();
    }

    [Fact]
    public void Matches_RespectsPriorityOrderingInList()
    {
        var tenantId = TenantId.New();
        var groceries = CategoryId.New();
        var other = CategoryId.New();
        var low = CategorizationRule.Create(tenantId, "Low", "continente", other, priority: 1);
        var high = CategorizationRule.Create(tenantId, "High", "continente", groceries, priority: 50);

        var match = new[] { low, high }
            .OrderByDescending(r => r.Priority)
            .First(r => r.Matches("Continente Lisboa"));

        match.CategoryId.Should().Be(groceries);
        match.Priority.Should().Be(50);
    }
}
