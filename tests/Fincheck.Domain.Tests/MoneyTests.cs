using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;

namespace Fincheck.Domain.Tests;

public class MoneyTests
{
    [Fact]
    public void Create_WithNonNegativeAmount_Succeeds()
    {
        var result = Money.Create(42.50m, Currency.EUR);

        result.IsSuccess.Should().BeTrue();
        result.Value.Amount.Should().Be(42.50m);
        result.Value.Currency.Should().Be(Currency.EUR);
    }

    [Fact]
    public void Create_WithNegativeAmount_Fails()
    {
        var result = Money.Create(-1m, Currency.EUR);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.Money.Negative);
    }

    [Fact]
    public void FromSigned_AllowsNegativeAmounts()
    {
        var money = Money.FromSigned(-15.00m, Currency.EUR);

        money.Amount.Should().Be(-15.00m);
        money.Currency.Should().Be(Currency.EUR);
    }

    [Fact]
    public void Add_SameCurrency_ReturnsSum()
    {
        var a = Money.Create(10m, Currency.EUR).Value;
        var b = Money.Create(5m, Currency.EUR).Value;

        a.Add(b).Amount.Should().Be(15m);
    }
}
