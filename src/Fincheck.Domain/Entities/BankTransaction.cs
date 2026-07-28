using Fincheck.Domain.Common;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class BankTransaction : Entity
{
    public const int MaxDescriptionLength = 500;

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
    public Money Amount { get; private set; }
    public string Description { get; private set; }
    public DateTimeOffset BookedAt { get; private set; }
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
            TruncateDescription(description),
            bookedAt,
            categoryId: null,
            isCategorized: false,
            isAnomaly: false);
    }

    internal static string TruncateDescription(string? description)
    {
        var trimmed = (description ?? string.Empty).Trim();
        if (trimmed.Length <= MaxDescriptionLength)
            return trimmed;
        return trimmed[..(MaxDescriptionLength - 1)] + "…";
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

    /// <summary>
    /// Manual correction after import/OCR (wrong amount, sign, description or date).
    /// Clears the anomaly flag by default when the user confirms the corrected values.
    /// </summary>
    public void CorrectImportedValues(
        Money amount,
        string description,
        DateTimeOffset bookedAt,
        bool clearAnomaly = true)
    {
        Amount = amount;
        Description = TruncateDescription(description);
        BookedAt = bookedAt;
        if (clearAnomaly)
            IsAnomaly = false;
    }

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
