using System.Text.RegularExpressions;
using Fincheck.Domain.Errors;
using Fincheck.Shared;

namespace Fincheck.Domain.ValueObjects;

public sealed partial class Nif
{
    public string Value { get; }

    private Nif(string value) => Value = value;

    public static Result<Nif> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DomainErrors.Nif.Empty;

        var normalized = value.Trim().ToUpperInvariant();

        // Accepts PT NIF (9 digits) or BR CNPJ/CPF digit sequences (11 or 14).
        if (!NifPattern().IsMatch(normalized))
            return DomainErrors.Nif.Invalid;

        return new Nif(normalized);
    }

    internal static Nif Rehydrate(string value) => new(value);

    public override string ToString() => Value;

    public override bool Equals(object? obj) =>
        obj is Nif other && Value == other.Value;

    public override int GetHashCode() => Value.GetHashCode();

    [GeneratedRegex(@"^(\d{9}|\d{11}|\d{14})$")]
    private static partial Regex NifPattern();
}
