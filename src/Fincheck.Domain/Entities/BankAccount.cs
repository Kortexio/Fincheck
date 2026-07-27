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
        DateTimeOffset? lastSyncedAt)
    {
        Id = id;
        TenantId = tenantId;
        BankConnectionId = bankConnectionId;
        Iban = iban;
        BankName = bankName;
        Currency = currency;
        Balance = balance;
        LastSyncedAt = lastSyncedAt;
    }

    public BankAccountId Id { get; }
    public TenantId TenantId { get; }
    public BankConnectionId BankConnectionId { get; }
    public Iban Iban { get; private set; }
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
        Money? balance = null)
    {
        return new BankAccount(
            BankAccountId.New(),
            tenantId,
            bankConnectionId,
            iban,
            bankName.Trim(),
            currency,
            balance ?? Money.Zero(currency),
            lastSyncedAt: null);
    }

    public void UpdateBalance(Money balance, DateTimeOffset syncedAt)
    {
        Balance = balance;
        LastSyncedAt = syncedAt;
    }

    internal static BankAccount Rehydrate(
        BankAccountId id,
        TenantId tenantId,
        BankConnectionId bankConnectionId,
        Iban iban,
        string bankName,
        Currency currency,
        Money balance,
        DateTimeOffset? lastSyncedAt) =>
        new(id, tenantId, bankConnectionId, iban, bankName, currency, balance, lastSyncedAt);
}
