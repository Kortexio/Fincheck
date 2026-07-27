using System.Text.RegularExpressions;
using Fincheck.Domain.Errors;
using Fincheck.Shared;

namespace Fincheck.Domain.ValueObjects;

public sealed partial class Iban
{
    public string Value { get; }

    private Iban(string value) => Value = value;

    public static Result<Iban> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DomainErrors.Iban.Empty;

        var normalized = value.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

        if (normalized.Length is < 15 or > 34 || !IbanPattern().IsMatch(normalized))
            return DomainErrors.Iban.Invalid;

        return new Iban(normalized);
    }

    internal static Iban Rehydrate(string value) => new(value);

    public override string ToString() => Value;

    public override bool Equals(object? obj) =>
        obj is Iban other && Value == other.Value;

    public override int GetHashCode() => Value.GetHashCode();

    [GeneratedRegex(@"^[A-Z]{2}\d{2}[A-Z0-9]+$")]
    private static partial Regex IbanPattern();
}
