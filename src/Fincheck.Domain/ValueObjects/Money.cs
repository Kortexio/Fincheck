using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Shared;

namespace Fincheck.Domain.ValueObjects;

public readonly record struct Money
{
    public decimal Amount { get; }
    public Currency Currency { get; }

    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    /// <summary>
    /// Creates a non-negative monetary amount (e.g. invoice totals).
    /// </summary>
    public static Result<Money> Create(decimal amount, Currency currency) =>
        amount < 0
            ? Result<Money>.Failure(DomainErrors.Money.Negative)
            : Result<Money>.Success(new Money(amount, currency));

    /// <summary>
    /// Creates a signed monetary amount (balances, forecasts, net flows).
    /// </summary>
    public static Money FromSigned(decimal amount, Currency currency) =>
        new(amount, currency);

    public static Money Zero(Currency currency) => new(0m, currency);

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount - other.Amount, Currency);
    }

    private void EnsureSameCurrency(Money other)
    {
        if (Currency != other.Currency)
            throw new Common.CurrencyMismatchException(Currency, other.Currency);
    }

    public override string ToString() => $"{Amount:0.00} {Currency}";
}
