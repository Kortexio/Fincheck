using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

/// <summary>Entity profile (company or individual) — lives in the tenant PostgreSQL schema (one row per tenant).</summary>
public sealed class Company : Entity
{
    private Company(
        CompanyId id,
        TenantId tenantId,
        EntityType entityType,
        string name,
        string? legalName,
        Nif? nif,
        string? addressLine,
        string? city,
        string? postalCode,
        string? country,
        string? phone,
        string? contactEmail)
    {
        Id = id;
        TenantId = tenantId;
        EntityType = entityType;
        Name = name;
        LegalName = legalName;
        Nif = nif;
        AddressLine = addressLine;
        City = city;
        PostalCode = postalCode;
        Country = country;
        Phone = phone;
        ContactEmail = contactEmail;
    }

    public CompanyId Id { get; }
    public TenantId TenantId { get; }
    public EntityType EntityType { get; private set; }
    public string Name { get; private set; }
    public string? LegalName { get; private set; }
    public Nif? Nif { get; private set; }
    public string? AddressLine { get; private set; }
    public string? City { get; private set; }
    public string? PostalCode { get; private set; }
    public string? Country { get; private set; }
    public string? Phone { get; private set; }
    public string? ContactEmail { get; private set; }

    public bool IsComplete =>
        Nif is not null
        && (!string.IsNullOrWhiteSpace(AddressLine) || !string.IsNullOrWhiteSpace(City));

    public static Result<Company> Create(
        TenantId tenantId,
        string name,
        string? legalName = null,
        string? nif = null,
        string? addressLine = null,
        string? city = null,
        string? postalCode = null,
        string? country = null,
        string? phone = null,
        string? contactEmail = null,
        EntityType entityType = EntityType.Company)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Company.NameRequired;

        var company = new Company(
            CompanyId.New(),
            tenantId,
            entityType,
            name.Trim(),
            null,
            null,
            null,
            null,
            null,
            "PT",
            null,
            null);

        var update = company.UpdateProfile(
            name,
            legalName,
            nif,
            addressLine,
            city,
            postalCode,
            country ?? "PT",
            phone,
            contactEmail,
            entityType);
        if (update.IsFailure)
            return Result.Failure<Company>(update.Error);

        return company;
    }

    public Result UpdateProfile(
        string name,
        string? legalName,
        string? nif,
        string? addressLine,
        string? city,
        string? postalCode,
        string? country,
        string? phone,
        string? contactEmail,
        EntityType entityType = EntityType.Company)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Company.NameRequired;

        if (entityType is not EntityType.Company and not EntityType.Individual)
            return DomainErrors.Company.InvalidEntityType;

        Nif? parsedNif = null;
        if (!string.IsNullOrWhiteSpace(nif))
        {
            var nifResult = Nif.Create(nif);
            if (nifResult.IsFailure)
                return nifResult.Error;
            parsedNif = nifResult.Value;
        }

        string? parsedEmail = null;
        if (!string.IsNullOrWhiteSpace(contactEmail))
        {
            var emailResult = Email.Create(contactEmail);
            if (emailResult.IsFailure)
                return emailResult.Error;
            parsedEmail = emailResult.Value.Value;
        }

        EntityType = entityType;
        Name = name.Trim();
        LegalName = entityType == EntityType.Individual ? null : TrimOrNull(legalName);
        Nif = parsedNif;
        AddressLine = TrimOrNull(addressLine);
        City = TrimOrNull(city);
        PostalCode = TrimOrNull(postalCode);
        Country = string.IsNullOrWhiteSpace(country) ? "PT" : country.Trim().ToUpperInvariant();
        Phone = TrimOrNull(phone);
        ContactEmail = parsedEmail;
        return Result.Success();
    }

    public void Anonymize()
    {
        Name = "REDACTED";
        LegalName = null;
        Nif = null;
        AddressLine = null;
        City = null;
        PostalCode = null;
        Country = null;
        Phone = null;
        ContactEmail = null;
    }

    internal static Company Rehydrate(
        CompanyId id,
        TenantId tenantId,
        string name,
        string? legalName,
        Nif? nif,
        string? addressLine,
        string? city,
        string? postalCode,
        string? country,
        string? phone,
        string? contactEmail,
        EntityType entityType = EntityType.Company) =>
        new(id, tenantId, entityType, name, legalName, nif, addressLine, city, postalCode, country, phone, contactEmail);

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
