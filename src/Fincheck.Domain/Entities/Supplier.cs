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
        int approvalCountWithoutCorrection,
        string? legalName = null,
        string? sector = null,
        string? address = null)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Nif = nif;
        Iban = iban;
        AutoApproveAfterCount = autoApproveAfterCount;
        ApprovalCountWithoutCorrection = approvalCountWithoutCorrection;
        LegalName = legalName;
        Sector = sector;
        Address = address;
    }

    public SupplierId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public Nif? Nif { get; private set; }
    public Iban? Iban { get; private set; }
    public int AutoApproveAfterCount { get; private set; }
    public int ApprovalCountWithoutCorrection { get; private set; }
    public string? LegalName { get; private set; }
    public string? Sector { get; private set; }
    public string? Address { get; private set; }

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

    /// <summary>
    /// Applies public company data from NIF lookup. Only non-empty values update fields.
    /// Name is synced from LegalName only when Name is empty or still equals the previous LegalName.
    /// </summary>
    public void ApplyEnrichment(string? legalName, string? sector, string? address)
    {
        var previousLegalName = LegalName;

        if (!string.IsNullOrWhiteSpace(legalName))
            LegalName = legalName.Trim();

        if (!string.IsNullOrWhiteSpace(sector))
            Sector = sector.Trim();

        if (!string.IsNullOrWhiteSpace(address))
            Address = address.Trim();

        if (string.IsNullOrWhiteSpace(LegalName))
            return;

        var nameEmpty = string.IsNullOrWhiteSpace(Name);
        var nameMatchesOldLegal = !string.IsNullOrWhiteSpace(previousLegalName)
            && string.Equals(Name, previousLegalName, StringComparison.OrdinalIgnoreCase);

        if (nameEmpty || nameMatchesOldLegal)
            Name = LegalName;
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
        LegalName = null;
        Sector = null;
        Address = null;
    }

    internal static Supplier Rehydrate(
        SupplierId id,
        TenantId tenantId,
        string name,
        Nif? nif,
        Iban? iban,
        int autoApproveAfterCount,
        int approvalCountWithoutCorrection,
        string? legalName = null,
        string? sector = null,
        string? address = null) =>
        new(id, tenantId, name, nif, iban, autoApproveAfterCount, approvalCountWithoutCorrection,
            legalName, sector, address);
}
