using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Features.Suppliers;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class EnrichSupplierCommandHandlerTests
{
    private readonly ISupplierRepository _suppliers = Substitute.For<ISupplierRepository>();
    private readonly ISupplierEnricher _enricher = Substitute.For<ISupplierEnricher>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private EnrichSupplierCommandHandler CreateSut() =>
        new(_suppliers, _enricher, _tenantContext, _uow);

    public EnrichSupplierCommandHandlerTests()
    {
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
    }

    [Fact]
    public async Task Handle_WhenValidNif_AppliesEnrichmentAndSaves()
    {
        var nif = Nif.Create("502757191").Value;
        var supplier = Supplier.Create(_tenantId, "Demo Lda", nif).Value;
        _suppliers.GetByIdAsync(supplier.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(supplier);
        _enricher.EnrichByNifAsync(nif.Value, Arg.Any<CancellationToken>())
            .Returns(new SupplierEnrichment(nif.Value, "Empresa Demo SA", "Comércio", "Lisboa, Portugal", true));

        var result = await CreateSut().Handle(new EnrichSupplierCommand(supplier.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        supplier.LegalName.Should().Be("Empresa Demo SA");
        supplier.Sector.Should().Be("Comércio");
        supplier.Address.Should().Be("Lisboa, Portugal");
        supplier.Name.Should().Be("Demo Lda");
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenMissingNif_Fails()
    {
        var supplier = Supplier.Create(_tenantId, "Sem NIF").Value;
        _suppliers.GetByIdAsync(supplier.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(supplier);

        var result = await CreateSut().Handle(new EnrichSupplierCommand(supplier.Id.Value), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.Supplier.NifRequired);
        await _enricher.DidNotReceive().EnrichByNifAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenNotFound_Fails()
    {
        _suppliers.GetByIdAsync(Arg.Any<SupplierId>(), _tenantId, Arg.Any<CancellationToken>())
            .Returns((Supplier?)null);

        var result = await CreateSut().Handle(new EnrichSupplierCommand(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.Supplier.NotFound);
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
