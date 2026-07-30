using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Xunit;

namespace Fincheck.Domain.Tests;

public sealed class CompanyEntityTypeTests
{
    [Fact]
    public void Individual_clears_legal_name_on_update()
    {
        var tenantId = TenantId.From(Guid.NewGuid());
        var created = Company.Create(
            tenantId,
            "Acme Lda",
            legalName: "Acme Sociedade",
            nif: "123456789",
            city: "Lisboa",
            entityType: EntityType.Company);
        Assert.True(created.IsSuccess);

        var company = created.Value;
        var updated = company.UpdateProfile(
            "João Silva",
            legalName: "should-clear",
            nif: "123456789",
            addressLine: null,
            city: "Porto",
            postalCode: null,
            country: "PT",
            phone: null,
            contactEmail: null,
            entityType: EntityType.Individual);

        Assert.True(updated.IsSuccess);
        Assert.Equal(EntityType.Individual, company.EntityType);
        Assert.Null(company.LegalName);
        Assert.Equal("João Silva", company.Name);
        Assert.True(company.IsComplete);
    }

    [Fact]
    public void Company_keeps_legal_name()
    {
        var tenantId = TenantId.From(Guid.NewGuid());
        var created = Company.Create(
            tenantId,
            "Acme",
            legalName: "Acme SA",
            nif: "123456789",
            city: "Lisboa",
            entityType: EntityType.Company);
        Assert.True(created.IsSuccess);
        Assert.Equal("Acme SA", created.Value.LegalName);
        Assert.Equal(EntityType.Company, created.Value.EntityType);
    }
}
