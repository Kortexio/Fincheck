using Fincheck.Domain.Enums;

namespace Fincheck.Domain.Common;

public sealed class CurrencyMismatchException : Exception
{
    public CurrencyMismatchException(Currency expected, Currency actual)
        : base($"Currency mismatch: expected {expected}, got {actual}.")
    {
        Expected = expected;
        Actual = actual;
    }

    public Currency Expected { get; }

    public Currency Actual { get; }
}
