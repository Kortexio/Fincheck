using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.Events;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class Invoice : AggregateRoot
{
    private Invoice(
        InvoiceId id,
        TenantId tenantId,
        SupplierId supplierId,
        Money total,
        DateOnly dueDate,
        InvoiceStatus status,
        BankTransactionId? matchedBankTransactionId = null)
    {
        Id = id;
        TenantId = tenantId;
        SupplierId = supplierId;
        Total = total;
        DueDate = dueDate;
        Status = status;
        MatchedBankTransactionId = matchedBankTransactionId;
    }

    public InvoiceId Id { get; }
    public TenantId TenantId { get; }
    public SupplierId SupplierId { get; private set; }
    public Money Total { get; private set; }
    public DateOnly DueDate { get; private set; }
    public InvoiceStatus Status { get; private set; }
    public BankTransactionId? MatchedBankTransactionId { get; private set; }

    public static Invoice CreateFromExtraction(
        TenantId tenantId,
        SupplierId supplierId,
        Money total,
        DateOnly dueDate)
    {
        // Newly extracted invoices always enter PendingReview (§4.8).
        return new Invoice(
            InvoiceId.New(),
            tenantId,
            supplierId,
            total,
            dueDate,
            InvoiceStatus.PendingReview);
    }

    public Result UpdatePendingFields(Money total, DateOnly dueDate, SupplierId? supplierId = null)
    {
        if (Status is not InvoiceStatus.PendingReview)
            return Result.Failure(DomainErrors.Invoice.CannotApproveNonPending);

        Total = total;
        DueDate = dueDate;
        if (supplierId.HasValue)
            SupplierId = supplierId.Value;

        return Result.Success();
    }

    public Result Approve()
    {
        if (Status is not InvoiceStatus.PendingReview)
            return Result.Failure(DomainErrors.Invoice.CannotApproveNonPending);

        Status = InvoiceStatus.Approved;
        Raise(new InvoiceApproved(TenantId, Id, DateTimeOffset.UtcNow));
        return Result.Success();
    }

    public Result Reject()
    {
        if (Status is not InvoiceStatus.PendingReview)
            return Result.Failure(DomainErrors.Invoice.CannotRejectNonPending);

        Status = InvoiceStatus.Rejected;
        Raise(new InvoiceRejected(TenantId, Id, DateTimeOffset.UtcNow));
        return Result.Success();
    }

    public Result MarkPaid()
    {
        if (Status is not (InvoiceStatus.Approved or InvoiceStatus.Overdue))
            return Result.Failure(DomainErrors.Invoice.CannotMarkPaid);

        Status = InvoiceStatus.Paid;
        Raise(new InvoicePaid(TenantId, Id, DateTimeOffset.UtcNow));
        return Result.Success();
    }

    public Result ReconcileWith(BankTransactionId transactionId)
    {
        if (Status is InvoiceStatus.Rejected)
            return Result.Failure(DomainErrors.Invoice.CannotMarkPaid);

        MatchedBankTransactionId = transactionId;
        if (Status is InvoiceStatus.Approved or InvoiceStatus.Overdue)
        {
            Status = InvoiceStatus.Paid;
            Raise(new InvoicePaid(TenantId, Id, DateTimeOffset.UtcNow));
        }

        return Result.Success();
    }

    public void ClearReconciliation() => MatchedBankTransactionId = null;

    public bool IsOverdue(DateOnly today) =>
        Status is InvoiceStatus.Approved && DueDate < today;

    public void MarkOverdueIfNeeded(DateOnly today)
    {
        if (IsOverdue(today))
            Status = InvoiceStatus.Overdue;
    }

    internal static Invoice Rehydrate(
        InvoiceId id,
        TenantId tenantId,
        SupplierId supplierId,
        Money total,
        DateOnly dueDate,
        InvoiceStatus status,
        BankTransactionId? matchedBankTransactionId = null) =>
        new(id, tenantId, supplierId, total, dueDate, status, matchedBankTransactionId);
}
