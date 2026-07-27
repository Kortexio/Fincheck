using Fincheck.Domain.Common;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class Supplier : Entity
{
    private Supplier(
        SupplierId id,
        TenantId tenantId,
        string name,
        Nif? nif,
        Iban? iban,
        int autoApproveAfterCount,
        int approvalCountWithoutCorrection)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Nif = nif;
        Iban = iban;
        AutoApproveAfterCount = autoApproveAfterCount;
        ApprovalCountWithoutCorrection = approvalCountWithoutCorrection;
    }

    public SupplierId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public Nif? Nif { get; private set; }
    public Iban? Iban { get; private set; }
    public int AutoApproveAfterCount { get; private set; }
    public int ApprovalCountWithoutCorrection { get; private set; }

    public static Result<Supplier> Create(
        TenantId tenantId,
        string name,
        Nif? nif = null,
        Iban? iban = null,
        int autoApproveAfterCount = 3)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Supplier.NameRequired;

        if (autoApproveAfterCount < 0)
            throw new ArgumentOutOfRangeException(nameof(autoApproveAfterCount));

        return new Supplier(
            SupplierId.New(),
            tenantId,
            name.Trim(),
            nif,
            iban,
            autoApproveAfterCount,
            approvalCountWithoutCorrection: 0);
    }

    public void MarkApprovedWithoutCorrection() => ApprovalCountWithoutCorrection++;

    public void ResetApprovalCount() => ApprovalCountWithoutCorrection = 0;

    public bool ShouldAutoApprove() =>
        AutoApproveAfterCount > 0 &&
        ApprovalCountWithoutCorrection >= AutoApproveAfterCount;

    public void ConfigureAutoApprove(int afterCount)
    {
        if (afterCount < 0)
            throw new ArgumentOutOfRangeException(nameof(afterCount));

        AutoApproveAfterCount = afterCount;
    }

    /// <summary>RGPD anonymization — redacts supplier PII.</summary>
    public void Anonymize()
    {
        Name = "REDACTED";
        Nif = null;
        Iban = null;
    }

    internal static Supplier Rehydrate(
        SupplierId id,
        TenantId tenantId,
        string name,
        Nif? nif,
        Iban? iban,
        int autoApproveAfterCount,
        int approvalCountWithoutCorrection) =>
        new(id, tenantId, name, nif, iban, autoApproveAfterCount, approvalCountWithoutCorrection);
}
