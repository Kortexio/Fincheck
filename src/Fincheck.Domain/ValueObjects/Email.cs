using System.Net.Mail;
using Fincheck.Domain.Errors;
using Fincheck.Shared;

namespace Fincheck.Domain.ValueObjects;

public sealed class Email
{
    public string Value { get; }

    private Email(string value) => Value = value;

    public static Result<Email> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DomainErrors.Email.Empty;

        var normalized = value.Trim().ToLowerInvariant();

        try
        {
            _ = new MailAddress(normalized);
        }
        catch (FormatException)
        {
            return DomainErrors.Email.Invalid;
        }

        return new Email(normalized);
    }

    internal static Email Rehydrate(string value) => new(value);

    public override string ToString() => Value;

    public override bool Equals(object? obj) =>
        obj is Email other && Value == other.Value;

    public override int GetHashCode() => Value.GetHashCode();
}
