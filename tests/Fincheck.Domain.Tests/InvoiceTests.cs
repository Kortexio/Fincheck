using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;

namespace Fincheck.Domain.Tests;

public class InvoiceTests
{
    [Fact]
    public void Approve_WhenPendingReview_Succeeds()
    {
        var invoice = CreatePendingInvoice();

        var result = invoice.Approve();

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceStatus.Approved);
    }

    [Fact]
    public void Approve_WhenAlreadyApproved_Fails()
    {
        var invoice = CreatePendingInvoice();
        invoice.Approve();

        var result = invoice.Approve();

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.Invoice.CannotApproveNonPending);
        invoice.Status.Should().Be(InvoiceStatus.Approved);
    }

    private static Invoice CreatePendingInvoice() =>
        Invoice.CreateFromExtraction(
            TenantId.New(),
            SupplierId.New(),
            Money.Create(100m, Currency.EUR).Value,
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)));
}
