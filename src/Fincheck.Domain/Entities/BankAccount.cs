using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class BankAccount : Entity
{
    private BankAccount(
        BankAccountId id,
        TenantId tenantId,
        BankConnectionId bankConnectionId,
        Iban iban,
        string bankName,
        Currency currency,
        Money balance,
        DateTimeOffset? lastSyncedAt,
        SwiftCode? swift,
        string? externalAccountId)
    {
        Id = id;
        TenantId = tenantId;
        BankConnectionId = bankConnectionId;
        Iban = iban;
        BankName = bankName;
        Currency = currency;
        Balance = balance;
        LastSyncedAt = lastSyncedAt;
        Swift = swift;
        ExternalAccountId = externalAccountId;
    }

    public BankAccountId Id { get; }
    public TenantId TenantId { get; }
    public BankConnectionId BankConnectionId { get; }
    public Iban Iban { get; private set; }
    public SwiftCode? Swift { get; private set; }
    public string? ExternalAccountId { get; private set; }
    public string BankName { get; private set; }
    public Currency Currency { get; }
    public Money Balance { get; private set; }
    public DateTimeOffset? LastSyncedAt { get; private set; }

    public static BankAccount Create(
        TenantId tenantId,
        BankConnectionId bankConnectionId,
        Iban iban,
        string bankName,
        Currency currency,
        Money? balance = null,
        SwiftCode? swift = null,
        string? externalAccountId = null)
    {
        return new BankAccount(
            BankAccountId.New(),
            tenantId,
            bankConnectionId,
            iban,
            bankName.Trim(),
            currency,
            balance ?? Money.Zero(currency),
            lastSyncedAt: null,
            swift,
            string.IsNullOrWhiteSpace(externalAccountId) ? null : externalAccountId.Trim());
    }

    public void UpdateBalance(Money balance, DateTimeOffset syncedAt)
    {
        Balance = balance;
        LastSyncedAt = syncedAt;
    }

    public void UpdateDetails(string bankName, Iban iban, decimal balanceAmount)
    {
        BankName = bankName.Trim();
        Iban = iban;
        Balance = Money.FromSigned(balanceAmount, Currency);
    }

    public void SetSwift(SwiftCode? swift) => Swift = swift;

    public void SetExternalAccountId(string? externalAccountId) =>
        ExternalAccountId = string.IsNullOrWhiteSpace(externalAccountId)
            ? ExternalAccountId
            : externalAccountId.Trim();

    internal static BankAccount Rehydrate(
        BankAccountId id,
        TenantId tenantId,
        BankConnectionId bankConnectionId,
        Iban iban,
        string bankName,
        Currency currency,
        Money balance,
        DateTimeOffset? lastSyncedAt,
        SwiftCode? swift = null,
        string? externalAccountId = null) =>
        new(id, tenantId, bankConnectionId, iban, bankName, currency, balance, lastSyncedAt, swift, externalAccountId);
}
