using Fincheck.Domain.Common;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class BankTransaction : Entity
{
    private BankTransaction(
        BankTransactionId id,
        TenantId tenantId,
        BankAccountId bankAccountId,
        Money amount,
        string description,
        DateTimeOffset bookedAt,
        CategoryId? categoryId,
        bool isCategorized,
        bool isAnomaly)
    {
        Id = id;
        TenantId = tenantId;
        BankAccountId = bankAccountId;
        Amount = amount;
        Description = description;
        BookedAt = bookedAt;
        CategoryId = categoryId;
        IsCategorized = isCategorized;
        IsAnomaly = isAnomaly;
    }

    public BankTransactionId Id { get; }
    public TenantId TenantId { get; }
    public BankAccountId BankAccountId { get; }
    public Money Amount { get; }
    public string Description { get; private set; }
    public DateTimeOffset BookedAt { get; }
    public CategoryId? CategoryId { get; private set; }
    public bool IsCategorized { get; private set; }
    public bool IsAnomaly { get; private set; }

    public static BankTransaction Create(
        TenantId tenantId,
        BankAccountId bankAccountId,
        Money amount,
        string description,
        DateTimeOffset bookedAt)
    {
        return new BankTransaction(
            BankTransactionId.New(),
            tenantId,
            bankAccountId,
            amount,
            description.Trim(),
            bookedAt,
            categoryId: null,
            isCategorized: false,
            isAnomaly: false);
    }

    public void Categorize(CategoryId categoryId)
    {
        CategoryId = categoryId;
        IsCategorized = true;
    }

    public void ClearCategory()
    {
        CategoryId = null;
        IsCategorized = false;
    }

    public void MarkAnomaly(bool isAnomaly = true) => IsAnomaly = isAnomaly;

    /// <summary>RGPD anonymization — strips PII from the free-text description.</summary>
    public void Anonymize() => Description = "REDACTED";

    internal static BankTransaction Rehydrate(
        BankTransactionId id,
        TenantId tenantId,
        BankAccountId bankAccountId,
        Money amount,
        string description,
        DateTimeOffset bookedAt,
        CategoryId? categoryId,
        bool isCategorized,
        bool isAnomaly) =>
        new(id, tenantId, bankAccountId, amount, description, bookedAt, categoryId, isCategorized, isAnomaly);
}
