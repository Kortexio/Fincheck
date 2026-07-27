using Fincheck.Domain.Errors;
using Fincheck.Shared;

namespace Fincheck.Domain.ValueObjects;

public readonly record struct ConfidenceScore
{
    public decimal Value { get; }

    private ConfidenceScore(decimal value) => Value = value;

    public static Result<ConfidenceScore> Create(decimal value) =>
        value is < 0 or > 100
            ? Result<ConfidenceScore>.Failure(DomainErrors.ConfidenceScore.OutOfRange)
            : Result<ConfidenceScore>.Success(new ConfidenceScore(value));

    internal static ConfidenceScore Rehydrate(decimal value) => new(value);

    public override string ToString() => $"{Value:0.##}%";
}
