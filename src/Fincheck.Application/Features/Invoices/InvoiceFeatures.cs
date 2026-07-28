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
    private readonly ISupplierRepository _suppliers;
    private readonly IDocumentRepository _documents;
    private readonly ITenantContext _tenantContext;

    public ListPendingReviewQueryHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        IDocumentRepository documents,
        ITenantContext tenantContext)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _documents = documents;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(ListPendingReviewQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InvoiceDto>>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.GetPendingReviewAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = new List<InvoiceDto>();
        foreach (var invoice in invoices)
            dtos.Add(await MapAsync(invoice, _suppliers, _documents, _tenantContext.TenantId, cancellationToken));

        return Result.Success<IReadOnlyList<InvoiceDto>>(dtos);
    }

    internal static InvoiceDto Map(Invoice i) =>
        new(i.Id.Value, i.SupplierId.Value, i.Total.Amount, i.Total.Currency.ToString(), i.DueDate, i.Status,
            MatchedBankTransactionId: i.MatchedBankTransactionId?.Value);

    internal static async Task<InvoiceDto> MapAsync(
        Invoice i,
        ISupplierRepository suppliers,
        IDocumentRepository documents,
        TenantId tenantId,
        CancellationToken ct)
    {
        var supplier = await suppliers.GetByIdAsync(i.SupplierId, tenantId, ct);
        var document = await documents.FindByInvoiceIdAsync(i.Id, tenantId, ct);
        return new InvoiceDto(
            i.Id.Value,
            i.SupplierId.Value,
            i.Total.Amount,
            i.Total.Currency.ToString(),
            i.DueDate,
            i.Status,
            supplier?.Name,
            InvoiceNumber: null,
            Confidence: document?.Confidence.Value,
            MatchedBankTransactionId: i.MatchedBankTransactionId?.Value,
            LineItems: ParseLineItems(document?.ExtractionJson),
            SupplierNif: supplier?.Nif?.Value);
    }

    internal static IReadOnlyList<InvoiceLineItemDto>? ParseLineItems(string? extractionJson)
    {
        if (string.IsNullOrWhiteSpace(extractionJson))
            return null;

        try
        {
            var items = System.Text.Json.JsonSerializer.Deserialize<List<InvoiceLineItemDto>>(extractionJson);
            return items is { Count: > 0 } ? items : null;
        }
        catch
        {
            return null;
        }
    }

    internal static string? SerializeLineItems(IReadOnlyList<ExtractedLineItem>? items)
    {
        if (items is null || items.Count == 0)
            return null;

        var dtos = items.Select(i => new InvoiceLineItemDto(i.Description, i.Qty, i.UnitPrice, i.VatRate)).ToList();
        return System.Text.Json.JsonSerializer.Serialize(dtos);
    }
}

[RequirePermission(Permission.ApproveInvoices)]
public sealed record ApproveInvoiceCommand(Guid InvoiceId) : IRequest<Result>;

public sealed class ApproveInvoiceCommandHandler : IRequestHandler<ApproveInvoiceCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ISupplierRepository _suppliers;
    private readonly INifValidator _nifValidator;
    private readonly IActionAuditWriter _audit;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ApproveInvoiceCommandHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        INifValidator nifValidator,
        IActionAuditWriter audit,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _nifValidator = nifValidator;
        _audit = audit;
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

        var nifWarning = await SoftValidateSupplierNifAsync(invoice.SupplierId, cancellationToken);

        var result = invoice.Approve();
        if (result.IsFailure)
            return result;

        var supplier = await _suppliers.GetByIdAsync(invoice.SupplierId, _tenantContext.TenantId, cancellationToken);
        supplier?.MarkApprovedWithoutCorrection();

        await _uow.SaveChangesAsync(cancellationToken);

        var reason = nifWarning is null
            ? "Invoice approved"
            : $"Invoice approved (NIF warning: {nifWarning})";
        await _audit.WriteAsync(
            "ApproveInvoice",
            request.InvoiceId.ToString(),
            reason,
            Permission.ApproveInvoices,
            cancellationToken);

        return Result.Success();
    }

    private async Task<string?> SoftValidateSupplierNifAsync(SupplierId supplierId, CancellationToken ct)
    {
        var supplier = await _suppliers.GetByIdAsync(supplierId, _tenantContext.TenantId, ct);
        if (supplier?.Nif is null)
            return null;

        var validation = await _nifValidator.ValidateAsync(supplier.Nif.Value, ct);
        return validation.IsValid ? null : validation.Message ?? "NIF inválido";
    }
}

[RequirePermission(Permission.ApproveInvoices)]
public sealed record ApproveInvoicesBatchCommand(IReadOnlyList<Guid> InvoiceIds) : IRequest<Result<int>>;

public sealed class ApproveInvoicesBatchCommandHandler : IRequestHandler<ApproveInvoicesBatchCommand, Result<int>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ISupplierRepository _suppliers;
    private readonly INifValidator _nifValidator;
    private readonly IActionAuditWriter _audit;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ApproveInvoicesBatchCommandHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        INifValidator nifValidator,
        IActionAuditWriter audit,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _nifValidator = nifValidator;
        _audit = audit;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(ApproveInvoicesBatchCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        if (request.InvoiceIds is null || request.InvoiceIds.Count == 0)
            return Result.Failure<int>(Error.Validation("Invoice.Batch", "Selecione pelo menos uma fatura."));

        var approved = 0;
        foreach (var id in request.InvoiceIds.Distinct())
        {
            var invoice = await _invoices.GetByIdAsync(
                InvoiceId.From(id),
                _tenantContext.TenantId,
                cancellationToken);
            if (invoice is null)
                continue;

            var supplier = await _suppliers.GetByIdAsync(invoice.SupplierId, _tenantContext.TenantId, cancellationToken);
            if (supplier?.Nif is not null)
                await _nifValidator.ValidateAsync(supplier.Nif.Value, cancellationToken);

            var result = invoice.Approve();
            if (result.IsFailure)
                continue;

            supplier?.MarkApprovedWithoutCorrection();
            approved++;
            await _audit.WriteAsync(
                "ApproveInvoice",
                id.ToString(),
                "Batch invoice approved",
                Permission.ApproveInvoices,
                cancellationToken);
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(approved);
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

[RequirePermission(Permission.ApproveInvoices)]
public sealed record UpdateInvoiceReviewCommand(
    Guid InvoiceId,
    string SupplierName,
    decimal Total,
    DateOnly DueDate,
    string? InvoiceNumber = null,
    bool Approve = true) : IRequest<Result>;

public sealed class UpdateInvoiceReviewCommandHandler : IRequestHandler<UpdateInvoiceReviewCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ISupplierRepository _suppliers;
    private readonly INifValidator _nifValidator;
    private readonly IActionAuditWriter _audit;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UpdateInvoiceReviewCommandHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        INifValidator nifValidator,
        IActionAuditWriter audit,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _nifValidator = nifValidator;
        _audit = audit;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(UpdateInvoiceReviewCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var invoice = await _invoices.GetByIdAsync(
            InvoiceId.From(request.InvoiceId),
            _tenantContext.TenantId,
            cancellationToken);

        if (invoice is null)
            return Result.Failure(ApplicationErrors.Invoice.NotFound);

        SupplierId? supplierId = null;
        if (!string.IsNullOrWhiteSpace(request.SupplierName))
        {
            var existing = await _suppliers.FindByNameOrNifAsync(
                _tenantContext.TenantId,
                request.SupplierName.Trim(),
                nif: null,
                cancellationToken);

            if (existing is null)
            {
                var created = Supplier.Create(_tenantContext.TenantId, request.SupplierName.Trim());
                if (created.IsFailure)
                    return Result.Failure(created.Error);
                await _suppliers.AddAsync(created.Value, cancellationToken);
                supplierId = created.Value.Id;
            }
            else
            {
                supplierId = existing.Id;
                if (existing.Nif is not null)
                    await _nifValidator.ValidateAsync(existing.Nif.Value, cancellationToken);
            }
        }

        var money = Money.Create(request.Total, invoice.Total.Currency);
        if (money.IsFailure)
            return Result.Failure(money.Error);

        var corrected = request.Total != invoice.Total.Amount
                        || request.DueDate != invoice.DueDate
                        || (supplierId is not null && supplierId != invoice.SupplierId);

        var update = invoice.UpdatePendingFields(money.Value, request.DueDate, supplierId);
        if (update.IsFailure)
            return update;

        var supplier = await _suppliers.GetByIdAsync(
            supplierId ?? invoice.SupplierId,
            _tenantContext.TenantId,
            cancellationToken);

        if (corrected)
            supplier?.ResetApprovalCount();

        if (request.Approve)
        {
            var approve = invoice.Approve();
            if (approve.IsFailure)
                return approve;

            if (!corrected)
                supplier?.MarkApprovedWithoutCorrection();

            await _audit.WriteAsync(
                "ApproveInvoice",
                request.InvoiceId.ToString(),
                "Invoice reviewed and approved",
                Permission.ApproveInvoices,
                cancellationToken);
        }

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
    private readonly ISupplierRepository _suppliers;
    private readonly IDocumentRepository _documents;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public GetAccountsPayableQueryHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        IDocumentRepository documents,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _documents = documents;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(GetAccountsPayableQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InvoiceDto>>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.GetAccountsPayableAsync(_tenantContext.TenantId, cancellationToken);
        foreach (var invoice in invoices)
            invoice.MarkOverdueIfNeeded(_clock.Today);
        await _uow.SaveChangesAsync(cancellationToken);

        var dtos = new List<InvoiceDto>();
        foreach (var invoice in invoices)
            dtos.Add(await ListPendingReviewQueryHandler.MapAsync(
                invoice, _suppliers, _documents, _tenantContext.TenantId, cancellationToken));

        return Result.Success<IReadOnlyList<InvoiceDto>>(dtos);
    }
}

[RequirePermission(Permission.ManageDocuments)]
public sealed record ProcessEmailIngestionCommand : IRequest<Result<int>>;

/// <summary>Background job entry — tenant must already be set; filters emails by schema.</summary>
public sealed record SystemProcessEmailIngestionCommand(string SchemaName) : IRequest<Result<int>>;

public sealed class ProcessEmailIngestionCommandHandler
    : IRequestHandler<ProcessEmailIngestionCommand, Result<int>>,
      IRequestHandler<SystemProcessEmailIngestionCommand, Result<int>>
{
    private const decimal AutoApproveConfidenceThreshold = 85m;

    private readonly IEmailConnector _emailConnector;
    private readonly IPdfTextExtractor _pdfExtractor;
    private readonly IDocumentParser _parser;
    private readonly IDocumentNormalizer _normalizer;
    private readonly IReviewQueue _reviewQueue;
    private readonly IDocumentBlobStore _blobs;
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
        IDocumentBlobStore blobs,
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
        _blobs = blobs;
        _suppliers = suppliers;
        _invoices = invoices;
        _documents = documents;
        _ingestionLogs = ingestionLogs;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public Task<Result<int>> Handle(ProcessEmailIngestionCommand request, CancellationToken cancellationToken) =>
        ProcessAsync(schemaFilter: null, cancellationToken);

    public Task<Result<int>> Handle(SystemProcessEmailIngestionCommand request, CancellationToken cancellationToken) =>
        ProcessAsync(request.SchemaName, cancellationToken);

    private async Task<Result<int>> ProcessAsync(string? schemaFilter, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var emails = await _emailConnector.FetchUnprocessedAsync(cancellationToken);
        var processed = 0;

        foreach (var email in emails)
        {
            if (!string.IsNullOrWhiteSpace(schemaFilter) && !EmailMatchesTenant(email, schemaFilter))
                continue;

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
                    var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(attachment.Content))
                        .ToLowerInvariant();
                    if (await _documents.ExistsByContentHashAsync(_tenantContext.TenantId, hash, cancellationToken))
                        continue;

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

                    var stored = await _blobs.SaveAsync(
                        _tenantContext.TenantId,
                        document.Id,
                        attachment.FileName,
                        attachment.Content,
                        cancellationToken);
                    document.SetStoredFile(stored.StoragePath, stored.ContentHash);
                    document.MarkExtracted(normalized.Confidence);
                    document.SetExtractionJson(ListPendingReviewQueryHandler.SerializeLineItems(extracted.LineItems));

                    var autoApprove = supplier.ShouldAutoApprove()
                                      && normalized.Confidence.Value >= AutoApproveConfidenceThreshold;
                    if (autoApprove)
                    {
                        var approved = invoice.Approve();
                        if (approved.IsSuccess)
                        {
                            document.LinkToInvoice(invoice.Id);
                            supplier.MarkApprovedWithoutCorrection();
                        }
                        else
                        {
                            document.MarkNeedsReview();
                            document.LinkToInvoice(invoice.Id);
                            await _reviewQueue.EnqueueAsync(_tenantContext.TenantId, invoice, document, cancellationToken);
                        }
                    }
                    else
                    {
                        document.MarkNeedsReview();
                        document.LinkToInvoice(invoice.Id);
                        await _reviewQueue.EnqueueAsync(_tenantContext.TenantId, invoice, document, cancellationToken);
                    }

                    await _invoices.AddAsync(invoice, cancellationToken);
                    await _documents.AddAsync(document, cancellationToken);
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

    internal static bool EmailMatchesTenant(IncomingEmail email, string schemaName)
    {
        if (string.IsNullOrWhiteSpace(schemaName))
            return true;

        var slug = schemaName.Trim();
        if (!string.IsNullOrWhiteSpace(email.To)
            && email.To.Contains(slug, StringComparison.OrdinalIgnoreCase))
            return true;

        if (email.Subject.Contains(slug, StringComparison.OrdinalIgnoreCase))
            return true;

        return string.IsNullOrWhiteSpace(email.To)
               && !email.Subject.Contains('[')
               && !email.Subject.Contains("invoices+", StringComparison.OrdinalIgnoreCase);
    }
}

[RequirePermission(Permission.ViewInvoices)]
public sealed record SuggestInvoiceReconciliationsQuery(Guid? InvoiceId = null)
    : IRequest<Result<IReadOnlyList<ReconciliationSuggestionDto>>>;

public sealed class SuggestInvoiceReconciliationsQueryHandler
    : IRequestHandler<SuggestInvoiceReconciliationsQuery, Result<IReadOnlyList<ReconciliationSuggestionDto>>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly IBankTransactionRepository _transactions;
    private readonly ISupplierRepository _suppliers;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public SuggestInvoiceReconciliationsQueryHandler(
        IInvoiceRepository invoices,
        IBankTransactionRepository transactions,
        ISupplierRepository suppliers,
        ITenantContext tenantContext,
        IClock clock)
    {
        _invoices = invoices;
        _transactions = transactions;
        _suppliers = suppliers;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<ReconciliationSuggestionDto>>> Handle(
        SuggestInvoiceReconciliationsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<ReconciliationSuggestionDto>>(ApplicationErrors.Common.TenantRequired);

        var payable = await _invoices.GetAccountsPayableAsync(_tenantContext.TenantId, cancellationToken);
        var invoices = request.InvoiceId is null
            ? payable.Where(i => i.MatchedBankTransactionId is null).ToList()
            : payable.Where(i => i.Id.Value == request.InvoiceId.Value && i.MatchedBankTransactionId is null).ToList();

        var from = _clock.Today.AddDays(-90);
        var txs = (await _transactions.ListByPeriodAsync(_tenantContext.TenantId, from, _clock.Today, cancellationToken))
            .Where(t => t.Amount.Amount < 0)
            .ToList();

        var suggestions = new List<ReconciliationSuggestionDto>();
        foreach (var invoice in invoices)
        {
            var supplier = await _suppliers.GetByIdAsync(invoice.SupplierId, _tenantContext.TenantId, cancellationToken);
            foreach (var tx in txs)
            {
                var amountDiff = Math.Abs(Math.Abs(tx.Amount.Amount) - invoice.Total.Amount);
                if (amountDiff > Math.Max(0.5m, invoice.Total.Amount * 0.02m))
                    continue;
                if (tx.Amount.Currency != invoice.Total.Currency)
                    continue;

                var txDate = DateOnly.FromDateTime(tx.BookedAt.UtcDateTime);
                var dayDiff = Math.Abs(txDate.DayNumber - invoice.DueDate.DayNumber);
                if (dayDiff > 14)
                    continue;

                var score = 1m - (amountDiff / Math.Max(invoice.Total.Amount, 1m)) - dayDiff / 100m;
                var reason = $"Valor ±{amountDiff:0.00}, {dayDiff}d do vencimento";
                suggestions.Add(new ReconciliationSuggestionDto(
                    invoice.Id.Value,
                    tx.Id.Value,
                    $"{supplier?.Name ?? "Fornecedor"} · {invoice.Total.Amount:N2}",
                    $"{tx.Description} · {tx.Amount.Amount:N2}",
                    Math.Round(Math.Clamp(score, 0, 1) * 100m, 1),
                    reason));
            }
        }

        return Result.Success<IReadOnlyList<ReconciliationSuggestionDto>>(
            suggestions.OrderByDescending(s => s.Score).Take(50).ToList());
    }
}

[RequirePermission(Permission.ManageDocuments)]
public sealed record ConfirmInvoiceReconciliationCommand(Guid InvoiceId, Guid BankTransactionId) : IRequest<Result>;

public sealed class ConfirmInvoiceReconciliationCommandHandler
    : IRequestHandler<ConfirmInvoiceReconciliationCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ConfirmInvoiceReconciliationCommandHandler(
        IInvoiceRepository invoices,
        IBankTransactionRepository transactions,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _transactions = transactions;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(ConfirmInvoiceReconciliationCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var invoice = await _invoices.GetByIdAsync(
            InvoiceId.From(request.InvoiceId),
            _tenantContext.TenantId,
            cancellationToken);
        if (invoice is null)
            return Result.Failure(ApplicationErrors.Invoice.NotFound);

        var tx = await _transactions.GetByIdAsync(
            BankTransactionId.From(request.BankTransactionId),
            _tenantContext.TenantId,
            cancellationToken);
        if (tx is null)
            return Result.Failure(ApplicationErrors.BankTransaction.NotFound);

        var result = invoice.ReconcileWith(tx.Id);
        if (result.IsFailure)
            return result;

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
