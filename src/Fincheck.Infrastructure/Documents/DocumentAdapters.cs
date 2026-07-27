using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Documents;

public sealed class PdfTextExtractor : IPdfTextExtractor
{
    public Task<string> ExtractTextAsync(byte[] pdfContent, CancellationToken ct = default)
    {
        // Basic stub: decode as UTF-8 text (works for demo PDFs that are text-like).
        var text = Encoding.UTF8.GetString(pdfContent);
        if (string.IsNullOrWhiteSpace(text))
            text = Encoding.Latin1.GetString(pdfContent);
        return Task.FromResult(text);
    }
}

public sealed class DemoDocumentParser : IDocumentParser
{
    public Task<ExtractedInvoice> ParseAsync(string pdfText, CancellationToken ct = default)
    {
        var nif = Regex.Match(pdfText, @"\b(\d{9})\b").Groups[1].Value;
        var amountMatch = Regex.Match(pdfText, @"(\d+[.,]\d{2})\s*EUR", RegexOptions.IgnoreCase);
        var amount = 100m;
        if (amountMatch.Success &&
            decimal.TryParse(amountMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            amount = parsed;

        var dueMatch = Regex.Match(pdfText, @"Due\s+(\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase);
        var due = dueMatch.Success && DateOnly.TryParse(dueMatch.Groups[1].Value, out var d)
            ? d
            : DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));

        var supplier = pdfText.Contains("Demo", StringComparison.OrdinalIgnoreCase) ? "Demo Lda" : "Unknown Supplier";

        return Task.FromResult(new ExtractedInvoice(
            supplier,
            string.IsNullOrWhiteSpace(nif) ? null : nif,
            amount,
            Currency.EUR,
            due,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "INV-DEMO-001",
            0.85m));
    }
}

public sealed class DocumentNormalizer : IDocumentNormalizer
{
    public Task<NormalizedInvoice> NormalizeAsync(ExtractedInvoice extracted, CancellationToken ct = default)
    {
        Nif? nif = null;
        if (!string.IsNullOrWhiteSpace(extracted.SupplierNif))
        {
            var nifResult = Nif.Create(extracted.SupplierNif);
            if (nifResult.IsSuccess)
                nif = nifResult.Value;
        }

        var money = Money.Create(extracted.TotalAmount, extracted.Currency);
        var total = money.IsSuccess ? money.Value : Money.FromSigned(Math.Abs(extracted.TotalAmount), extracted.Currency);
        var confidence = ConfidenceScore.Create(Math.Clamp(extracted.Confidence * 100m, 0, 100));
        var score = confidence.IsSuccess ? confidence.Value : ConfidenceScore.Rehydrate(50);

        return Task.FromResult(new NormalizedInvoice(
            extracted.SupplierName.Trim(),
            nif,
            total,
            extracted.DueDate,
            extracted.IssueDate,
            extracted.InvoiceNumber,
            score));
    }
}

public sealed class ReviewQueue : IReviewQueue
{
    private readonly ILogger<ReviewQueue> _logger;

    public ReviewQueue(ILogger<ReviewQueue> logger) => _logger = logger;

    public Task EnqueueAsync(TenantId tenantId, Invoice invoice, Document? document, CancellationToken ct = default)
    {
        _logger.LogInformation(
            "Review queue: tenant {TenantId} invoice {InvoiceId} document {DocumentId}",
            tenantId.Value,
            invoice.Id.Value,
            document?.Id.Value);
        return Task.CompletedTask;
    }
}
