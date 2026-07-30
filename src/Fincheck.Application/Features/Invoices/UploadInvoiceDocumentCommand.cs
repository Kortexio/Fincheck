using System.Security.Cryptography;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Invoices;

[RequirePermission(Permission.ManageDocuments)]
public sealed record UploadInvoiceDocumentCommand(
    string FileName,
    byte[] Content) : IRequest<Result<Guid>>;

public sealed class UploadInvoiceDocumentCommandHandler : IRequestHandler<UploadInvoiceDocumentCommand, Result<Guid>>
{
    private const decimal AutoApproveConfidenceThreshold = 85m;

    private readonly IPdfTextExtractor _pdfExtractor;
    private readonly IDocumentParser _parser;
    private readonly IDocumentNormalizer _normalizer;
    private readonly IReviewQueue _reviewQueue;
    private readonly IDocumentBlobStore _blobs;
    private readonly ISupplierRepository _suppliers;
    private readonly IInvoiceRepository _invoices;
    private readonly IDocumentRepository _documents;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;
    private readonly IPlanGate _planGate;

    public UploadInvoiceDocumentCommandHandler(
        IPdfTextExtractor pdfExtractor,
        IDocumentParser parser,
        IDocumentNormalizer normalizer,
        IReviewQueue reviewQueue,
        IDocumentBlobStore blobs,
        ISupplierRepository suppliers,
        IInvoiceRepository invoices,
        IDocumentRepository documents,
        ITenantContext tenantContext,
        IUnitOfWork uow,
        IPlanGate planGate)
    {
        _pdfExtractor = pdfExtractor;
        _parser = parser;
        _normalizer = normalizer;
        _reviewQueue = reviewQueue;
        _blobs = blobs;
        _suppliers = suppliers;
        _invoices = invoices;
        _documents = documents;
        _tenantContext = tenantContext;
        _uow = uow;
        _planGate = planGate;
    }

    public async Task<Result<Guid>> Handle(UploadInvoiceDocumentCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var gate = await _planGate.EnsureActiveAsync(cancellationToken);
        if (gate.IsFailure)
            return Result.Failure<Guid>(gate.Error);

        if (request.Content.Length == 0)
            return Result.Failure<Guid>(Error.Validation("Document.Empty", "O ficheiro está vazio."));

        if (!request.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<Guid>(Error.Validation("Document.NotPdf", "Apenas PDF é suportado."));

        var hash = Convert.ToHexString(SHA256.HashData(request.Content)).ToLowerInvariant();
        if (await _documents.ExistsByContentHashAsync(_tenantContext.TenantId, hash, cancellationToken))
            return Result.Failure<Guid>(Error.Conflict("Document.Duplicate", "Este PDF já foi ingerido."));

        var text = await _pdfExtractor.ExtractTextAsync(request.Content, cancellationToken);
        var extracted = await _parser.ParseAsync(text, cancellationToken);
        var normalized = await _normalizer.NormalizeAsync(extracted, cancellationToken);

        var supplier = await ResolveSupplierAsync(normalized, cancellationToken);
        if (supplier is null)
            return Result.Failure<Guid>(Error.Validation("Document.Supplier", "Não foi possível identificar o fornecedor no PDF."));

        var invoice = Invoice.CreateFromExtraction(
            _tenantContext.TenantId,
            supplier.Id,
            normalized.Total,
            normalized.DueDate);

        var confidence = ConfidenceScore.Create(normalized.Confidence.Value);
        var document = Document.Create(
            _tenantContext.TenantId,
            request.FileName,
            DocumentType.Invoice,
            confidence.IsSuccess ? confidence.Value : null,
            sourceEmailId: null);

        var stored = await _blobs.SaveAsync(
            _tenantContext.TenantId,
            document.Id,
            request.FileName,
            request.Content,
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
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(document.Id.Value);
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

        if (string.IsNullOrWhiteSpace(normalized.SupplierName))
            return null;

        var created = Supplier.Create(_tenantContext.TenantId, normalized.SupplierName, normalized.SupplierNif);
        if (created.IsFailure)
            return null;

        await _suppliers.AddAsync(created.Value, ct);
        return created.Value;
    }
}
