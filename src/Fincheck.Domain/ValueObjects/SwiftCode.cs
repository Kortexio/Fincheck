using System.Text.RegularExpressions;
using Fincheck.Domain.Errors;
using Fincheck.Shared;

namespace Fincheck.Domain.ValueObjects;

/// <summary>SWIFT/BIC code (8 or 11 alphanumeric characters).</summary>
public sealed partial class SwiftCode
{
    public string Value { get; }

    private SwiftCode(string value) => Value = value;

    public static Result<SwiftCode?> CreateOptional(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Result.Success<SwiftCode?>(null);

        var normalized = value.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        if (normalized.Length is not (8 or 11) || !SwiftPattern().IsMatch(normalized))
            return DomainErrors.Swift.Invalid;

        return Result.Success<SwiftCode?>(new SwiftCode(normalized));
    }

    internal static SwiftCode? Rehydrate(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : new SwiftCode(value);

    public override string ToString() => Value;

    public override bool Equals(object? obj) =>
        obj is SwiftCode other && Value == other.Value;

    public override int GetHashCode() => Value.GetHashCode();

    [GeneratedRegex(@"^[A-Z]{4}[A-Z]{2}[A-Z0-9]{2}([A-Z0-9]{3})?$")]
    private static partial Regex SwiftPattern();
}
