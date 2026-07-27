using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Invoices;

[RequirePermission(Permission.ReviewDocuments)]
public sealed record ListPendingReviewQuery : IRequest<Result<IReadOnlyList<InvoiceDto>>>;

public sealed class ListPendingReviewQueryHandler : IRequestHandler<ListPendingReviewQuery, Result<IReadOnlyList<InvoiceDto>>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;

    public ListPendingReviewQueryHandler(IInvoiceRepository invoices, ITenantContext tenantContext)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(ListPendingReviewQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InvoiceDto>>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.GetPendingReviewAsync(_tenantContext.TenantId, cancellationToken);
        return Result.Success<IReadOnlyList<InvoiceDto>>(invoices.Select(Map).ToList());
    }

    internal static InvoiceDto Map(Invoice i) =>
        new(i.Id.Value, i.SupplierId.Value, i.Total.Amount, i.Total.Currency.ToString(), i.DueDate, i.Status);
}

[RequirePermission(Permission.ApproveInvoices)]
public sealed record ApproveInvoiceCommand(Guid InvoiceId) : IRequest<Result>;

public sealed class ApproveInvoiceCommandHandler : IRequestHandler<ApproveInvoiceCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ApproveInvoiceCommandHandler(
        IInvoiceRepository invoices,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(ApproveInvoiceCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var invoice = await _invoices.GetByIdAsync(
            InvoiceId.From(request.InvoiceId),
            _tenantContext.TenantId,
            cancellationToken);

        if (invoice is null)
            return Result.Failure(ApplicationErrors.Invoice.NotFound);

        var result = invoice.Approve();
        if (result.IsFailure)
            return result;

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ApproveInvoices)]
public sealed record RejectInvoiceCommand(Guid InvoiceId) : IRequest<Result>;

public sealed class RejectInvoiceCommandHandler : IRequestHandler<RejectInvoiceCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RejectInvoiceCommandHandler(
        IInvoiceRepository invoices,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(RejectInvoiceCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var invoice = await _invoices.GetByIdAsync(
            InvoiceId.From(request.InvoiceId),
            _tenantContext.TenantId,
            cancellationToken);

        if (invoice is null)
            return Result.Failure(ApplicationErrors.Invoice.NotFound);

        var result = invoice.Reject();
        if (result.IsFailure)
            return result;

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageInvoices)]
public sealed record UpdateInvoiceFieldsCommand(
    Guid InvoiceId,
    decimal Total,
    string Currency,
    DateOnly DueDate,
    Guid? SupplierId = null) : IRequest<Result>;

public sealed class UpdateInvoiceFieldsCommandHandler : IRequestHandler<UpdateInvoiceFieldsCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UpdateInvoiceFieldsCommandHandler(
        IInvoiceRepository invoices,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(UpdateInvoiceFieldsCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        if (!Enum.TryParse<Currency>(request.Currency, ignoreCase: true, out var currency))
            return Result.Failure(Error.Validation("Invoice.Currency", "Invalid currency."));

        var money = Money.Create(request.Total, currency);
        if (money.IsFailure)
            return Result.Failure(money.Error);

        var invoice = await _invoices.GetByIdAsync(
            InvoiceId.From(request.InvoiceId),
            _tenantContext.TenantId,
            cancellationToken);

        if (invoice is null)
            return Result.Failure(ApplicationErrors.Invoice.NotFound);

        var supplierId = request.SupplierId is null ? (SupplierId?)null : SupplierId.From(request.SupplierId.Value);
        var result = invoice.UpdatePendingFields(money.Value, request.DueDate, supplierId);
        if (result.IsFailure)
            return result;

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ViewInvoices)]
public sealed record ListInvoicesQuery(InvoiceStatus? Status = null, DateOnly? DueBefore = null)
    : IRequest<Result<IReadOnlyList<InvoiceDto>>>;

public sealed class ListInvoicesQueryHandler : IRequestHandler<ListInvoicesQuery, Result<IReadOnlyList<InvoiceDto>>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;

    public ListInvoicesQueryHandler(IInvoiceRepository invoices, ITenantContext tenantContext)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(ListInvoicesQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InvoiceDto>>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.ListAsync(
            _tenantContext.TenantId,
            request.Status,
            request.DueBefore,
            cancellationToken);

        return Result.Success<IReadOnlyList<InvoiceDto>>(
            invoices.Select(ListPendingReviewQueryHandler.Map).ToList());
    }
}

[RequirePermission(Permission.ViewInvoices)]
public sealed record GetAccountsPayableQuery : IRequest<Result<IReadOnlyList<InvoiceDto>>>;

public sealed class GetAccountsPayableQueryHandler : IRequestHandler<GetAccountsPayableQuery, Result<IReadOnlyList<InvoiceDto>>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;

    public GetAccountsPayableQueryHandler(IInvoiceRepository invoices, ITenantContext tenantContext)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(GetAccountsPayableQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InvoiceDto>>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.GetAccountsPayableAsync(_tenantContext.TenantId, cancellationToken);
        return Result.Success<IReadOnlyList<InvoiceDto>>(
            invoices.Select(ListPendingReviewQueryHandler.Map).ToList());
    }
}

[RequirePermission(Permission.ManageDocuments)]
public sealed record ProcessEmailIngestionCommand : IRequest<Result<int>>;

public sealed class ProcessEmailIngestionCommandHandler : IRequestHandler<ProcessEmailIngestionCommand, Result<int>>
{
    private readonly IEmailConnector _emailConnector;
    private readonly IPdfTextExtractor _pdfExtractor;
    private readonly IDocumentParser _parser;
    private readonly IDocumentNormalizer _normalizer;
    private readonly IReviewQueue _reviewQueue;
    private readonly ISupplierRepository _suppliers;
    private readonly IInvoiceRepository _invoices;
    private readonly IDocumentRepository _documents;
    private readonly IEmailIngestionLogRepository _ingestionLogs;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ProcessEmailIngestionCommandHandler(
        IEmailConnector emailConnector,
        IPdfTextExtractor pdfExtractor,
        IDocumentParser parser,
        IDocumentNormalizer normalizer,
        IReviewQueue reviewQueue,
        ISupplierRepository suppliers,
        IInvoiceRepository invoices,
        IDocumentRepository documents,
        IEmailIngestionLogRepository ingestionLogs,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _emailConnector = emailConnector;
        _pdfExtractor = pdfExtractor;
        _parser = parser;
        _normalizer = normalizer;
        _reviewQueue = reviewQueue;
        _suppliers = suppliers;
        _invoices = invoices;
        _documents = documents;
        _ingestionLogs = ingestionLogs;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(ProcessEmailIngestionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var emails = await _emailConnector.FetchUnprocessedAsync(cancellationToken);
        var processed = 0;

        foreach (var email in emails)
        {
            if (await _ingestionLogs.ExistsByMessageIdAsync(_tenantContext.TenantId, email.MessageId, cancellationToken))
                continue;

            var log = EmailIngestionLog.Create(_tenantContext.TenantId, email.MessageId, email.Subject);
            log.MarkProcessing();

            try
            {
                foreach (var attachment in email.Attachments.Where(a =>
                             a.ContentType.Contains("pdf", StringComparison.OrdinalIgnoreCase) ||
                             a.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
                {
                    var text = await _pdfExtractor.ExtractTextAsync(attachment.Content, cancellationToken);
                    var extracted = await _parser.ParseAsync(text, cancellationToken);
                    var normalized = await _normalizer.NormalizeAsync(extracted, cancellationToken);

                    var supplier = await ResolveSupplierAsync(normalized, cancellationToken);
                    if (supplier is null)
                    {
                        log.MarkFailed("Could not resolve supplier.");
                        await _ingestionLogs.AddAsync(log, cancellationToken);
                        continue;
                    }

                    var invoice = Invoice.CreateFromExtraction(
                        _tenantContext.TenantId,
                        supplier.Id,
                        normalized.Total,
                        normalized.DueDate);

                    var confidence = ConfidenceScore.Create(normalized.Confidence.Value);
                    var document = Document.Create(
                        _tenantContext.TenantId,
                        attachment.FileName,
                        DocumentType.Invoice,
                        confidence.IsSuccess ? confidence.Value : null,
                        email.MessageId);

                    document.MarkExtracted(normalized.Confidence);
                    document.MarkNeedsReview();
                    document.LinkToInvoice(invoice.Id);

                    await _invoices.AddAsync(invoice, cancellationToken);
                    await _documents.AddAsync(document, cancellationToken);
                    await _reviewQueue.EnqueueAsync(_tenantContext.TenantId, invoice, document, cancellationToken);
                    processed++;
                }

                log.MarkProcessed();
            }
            catch (Exception ex)
            {
                log.MarkFailed(ex.Message);
            }

            await _ingestionLogs.AddAsync(log, cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(processed);
    }

    private async Task<Supplier?> ResolveSupplierAsync(NormalizedInvoice normalized, CancellationToken ct)
    {
        var existing = await _suppliers.FindByNameOrNifAsync(
            _tenantContext.TenantId,
            normalized.SupplierName,
            normalized.SupplierNif,
            ct);

        if (existing is not null)
            return existing;

        var created = Supplier.Create(_tenantContext.TenantId, normalized.SupplierName, normalized.SupplierNif);
        if (created.IsFailure)
            return null;

        await _suppliers.AddAsync(created.Value, ct);
        return created.Value;
    }
}
