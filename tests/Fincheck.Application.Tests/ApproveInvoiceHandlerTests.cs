using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Invoices;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class ApproveInvoiceHandlerTests
{
    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly ISupplierRepository _suppliers = Substitute.For<ISupplierRepository>();
    private readonly INifValidator _nifValidator = Substitute.For<INifValidator>();
    private readonly IActionAuditWriter _audit = Substitute.For<IActionAuditWriter>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private ApproveInvoiceCommandHandler CreateSut() =>
        new(_invoices, _suppliers, _nifValidator, _audit, _tenantContext, _uow);

    public ApproveInvoiceHandlerTests()
    {
        _nifValidator.ValidateAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new NifValidationResult(true));
    }

    [Fact]
    public async Task Handle_WhenPendingInvoice_ApprovesAndSaves()
    {
        var invoice = CreatePendingInvoice();
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _invoices.GetByIdAsync(invoice.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(invoice);
        _suppliers.GetByIdAsync(invoice.SupplierId, _tenantId, Arg.Any<CancellationToken>())
            .Returns((Supplier?)null);

        var result = await CreateSut().Handle(new ApproveInvoiceCommand(invoice.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceStatus.Approved);
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _audit.Received(1).WriteAsync(
            "ApproveInvoice",
            invoice.Id.Value.ToString(),
            Arg.Any<string>(),
            Permission.ApproveInvoices,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenNoTenant_ReturnsTenantRequired()
    {
        _tenantContext.HasTenant.Returns(false);

        var result = await CreateSut().Handle(new ApproveInvoiceCommand(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Common.TenantRequired);
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenInvoiceMissing_ReturnsNotFound()
    {
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _invoices.GetByIdAsync(Arg.Any<InvoiceId>(), _tenantId, Arg.Any<CancellationToken>())
            .Returns((Invoice?)null);

        var result = await CreateSut().Handle(new ApproveInvoiceCommand(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Invoice.NotFound);
    }

    [Fact]
    public async Task Handle_WhenAlreadyApproved_ReturnsDomainFailure()
    {
        var invoice = CreatePendingInvoice();
        invoice.Approve();
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
        _invoices.GetByIdAsync(invoice.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(invoice);
        _suppliers.GetByIdAsync(invoice.SupplierId, _tenantId, Arg.Any<CancellationToken>())
            .Returns((Supplier?)null);

        var result = await CreateSut().Handle(new ApproveInvoiceCommand(invoice.Id.Value), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.Invoice.CannotApproveNonPending);
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private Invoice CreatePendingInvoice()
    {
        return Invoice.CreateFromExtraction(
            _tenantId,
            SupplierId.New(),
            Money.FromSigned(100m, Currency.EUR),
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)));
    }
}
