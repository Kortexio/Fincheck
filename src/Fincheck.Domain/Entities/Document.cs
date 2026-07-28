using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

public sealed class Document : Entity
{
    private Document(
        DocumentId id,
        TenantId tenantId,
        InvoiceId? invoiceId,
        DocumentType type,
        DocumentStatus status,
        string? sourceEmailId,
        string fileName,
        ConfidenceScore confidence,
        DateTimeOffset receivedAt,
        string? extractionJson = null,
        string? storagePath = null,
        string? contentHash = null)
    {
        Id = id;
        TenantId = tenantId;
        InvoiceId = invoiceId;
        Type = type;
        Status = status;
        SourceEmailId = sourceEmailId;
        FileName = fileName;
        Confidence = confidence;
        ReceivedAt = receivedAt;
        ExtractionJson = extractionJson;
        StoragePath = storagePath;
        ContentHash = contentHash;
    }

    public DocumentId Id { get; }
    public TenantId TenantId { get; }
    public InvoiceId? InvoiceId { get; private set; }
    public DocumentType Type { get; private set; }
    public DocumentStatus Status { get; private set; }
    public string? SourceEmailId { get; }
    public string FileName { get; }
    public ConfidenceScore Confidence { get; private set; }
    public DateTimeOffset ReceivedAt { get; }
    public string? ExtractionJson { get; private set; }
    public string? StoragePath { get; private set; }
    public string? ContentHash { get; private set; }

    public static Document Create(
        TenantId tenantId,
        string fileName,
        DocumentType type,
        ConfidenceScore? confidence = null,
        string? sourceEmailId = null)
    {
        var score = confidence ?? ConfidenceScore.Create(0).Value;

        return new Document(
            DocumentId.New(),
            tenantId,
            invoiceId: null,
            type,
            DocumentStatus.Received,
            sourceEmailId,
            fileName.Trim(),
            score,
            DateTimeOffset.UtcNow);
    }

    public void MarkProcessing() => Status = DocumentStatus.Processing;

    public void MarkExtracted(ConfidenceScore confidence)
    {
        Confidence = confidence;
        Status = DocumentStatus.Extracted;
    }

    public void SetExtractionJson(string? json) =>
        ExtractionJson = string.IsNullOrWhiteSpace(json) ? null : json;

    public void SetStoredFile(string storagePath, string contentHash)
    {
        StoragePath = storagePath.Trim();
        ContentHash = contentHash.Trim().ToLowerInvariant();
    }

    public void MarkNeedsReview() => Status = DocumentStatus.NeedsReview;

    public void LinkToInvoice(InvoiceId invoiceId)
    {
        InvoiceId = invoiceId;
        Status = DocumentStatus.Linked;
    }

    public void MarkFailed() => Status = DocumentStatus.Failed;

    public void Archive() => Status = DocumentStatus.Archived;

    internal static Document Rehydrate(
        DocumentId id,
        TenantId tenantId,
        InvoiceId? invoiceId,
        DocumentType type,
        DocumentStatus status,
        string? sourceEmailId,
        string fileName,
        ConfidenceScore confidence,
        DateTimeOffset receivedAt,
        string? extractionJson = null,
        string? storagePath = null,
        string? contentHash = null) =>
        new(id, tenantId, invoiceId, type, status, sourceEmailId, fileName, confidence, receivedAt,
            extractionJson, storagePath, contentHash);
}
