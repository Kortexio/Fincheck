using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using Tesseract;

namespace Fincheck.Infrastructure.Documents;

public sealed class PdfTextExtractor : IPdfTextExtractor
{
    private readonly DocumentsOptions _options;
    private readonly ILogger<PdfTextExtractor> _logger;

    public PdfTextExtractor(IOptions<DocumentsOptions> options, ILogger<PdfTextExtractor> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task<string> ExtractTextAsync(byte[] pdfContent, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var text = ExtractWithPdfPig(pdfContent);

        if (text.Trim().Length >= 40)
            return Task.FromResult(text);

        if (!string.IsNullOrWhiteSpace(_options.TessDataPath) && Directory.Exists(_options.TessDataPath))
        {
            try
            {
                var ocr = TryOcr(pdfContent);
                if (!string.IsNullOrWhiteSpace(ocr) && ocr.Trim().Length > text.Trim().Length)
                    return Task.FromResult(ocr);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Tesseract OCR failed; keeping PdfPig text.");
            }
        }

        if (string.IsNullOrWhiteSpace(text))
            text = Encoding.UTF8.GetString(pdfContent);

        return Task.FromResult(text);
    }

    private static string ExtractWithPdfPig(byte[] pdfContent)
    {
        try
        {
            using var document = PdfDocument.Open(pdfContent);
            var sb = new StringBuilder();
            foreach (var page in document.GetPages())
                sb.AppendLine(page.Text);
            return sb.ToString();
        }
        catch
        {
            return Encoding.UTF8.GetString(pdfContent);
        }
    }

    private string TryOcr(byte[] pdfContent)
    {
        // Tesseract expects an image; when TessDataPath is configured we attempt best-effort OCR
        // on raw bytes (works for image-like payloads / demo scans).
        using var engine = new TesseractEngine(_options.TessDataPath, "eng", EngineMode.Default);
        using var img = Pix.LoadFromMemory(pdfContent);
        using var page = engine.Process(img);
        return page.GetText() ?? string.Empty;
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
        var lineItems = ParseLineItems(pdfText);

        return Task.FromResult(new ExtractedInvoice(
            supplier,
            string.IsNullOrWhiteSpace(nif) ? null : nif,
            amount,
            Currency.EUR,
            due,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "INV-DEMO-001",
            0.85m,
            lineItems));
    }

    internal static IReadOnlyList<ExtractedLineItem> ParseLineItems(string pdfText)
    {
        var items = new List<ExtractedLineItem>();

        // Optional embedded JSON block: LINE_ITEMS:[...]
        var jsonMatch = Regex.Match(pdfText, @"LINE_ITEMS:\s*(\[[\s\S]*?\])", RegexOptions.IgnoreCase);
        if (jsonMatch.Success)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<LineItemJson>>(jsonMatch.Groups[1].Value);
                if (parsed is { Count: > 0 })
                {
                    foreach (var row in parsed)
                    {
                        items.Add(new ExtractedLineItem(
                            row.Description ?? "Item",
                            row.Qty <= 0 ? 1 : row.Qty,
                            row.UnitPrice,
                            row.VatRate));
                    }
                    return items;
                }
            }
            catch
            {
                // fall through to regex lines
            }
        }

        // Lines like: ITEM Description | qty x unit @ vat%
        foreach (Match m in Regex.Matches(
                     pdfText,
                     @"ITEM\s+(.+?)\s*\|\s*(\d+[.,]?\d*)\s*[xX×]\s*(\d+[.,]\d{2})\s*@\s*(\d+[.,]?\d*)%?",
                     RegexOptions.IgnoreCase))
        {
            var qty = ParseDecimal(m.Groups[2].Value) ?? 1m;
            var unit = ParseDecimal(m.Groups[3].Value) ?? 0m;
            var vat = ParseDecimal(m.Groups[4].Value) ?? 23m;
            items.Add(new ExtractedLineItem(m.Groups[1].Value.Trim(), qty, unit, vat));
        }

        if (items.Count == 0 && pdfText.Contains("Demo", StringComparison.OrdinalIgnoreCase))
        {
            items.Add(new ExtractedLineItem("Serviço de demonstração", 1, 100m, 23m));
        }

        return items;
    }

    private static decimal? ParseDecimal(string raw) =>
        decimal.TryParse(raw.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
            ? v
            : null;

    private sealed class LineItemJson
    {
        public string? Description { get; set; }
        public decimal Qty { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal VatRate { get; set; }
    }
}

public sealed class OllamaDocumentParser : IDocumentParser
{
    private readonly HttpClient _http;
    private readonly AiOptions _options;
    private readonly DemoDocumentParser _fallback;
    private readonly ILogger<OllamaDocumentParser> _logger;

    public OllamaDocumentParser(
        HttpClient http,
        IOptions<AiOptions> options,
        DemoDocumentParser fallback,
        ILogger<OllamaDocumentParser> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds));
    }

    public async Task<ExtractedInvoice> ParseAsync(string pdfText, CancellationToken ct = default)
    {
        try
        {
            var prompt =
                """
                Extract invoice fields from the following text. Reply with ONLY a JSON object:
                {"supplierName":"...","supplierNif":null|string,"totalAmount":number,"currency":"EUR","dueDate":"YYYY-MM-DD","issueDate":"YYYY-MM-DD"|null,"invoiceNumber":string|null,"confidence":0.0-1.0,"lineItems":[{"description":"...","qty":1,"unitPrice":0,"vatRate":23}]}

                Text:
                """ + pdfText[..Math.Min(pdfText.Length, 6000)];

            var payload = new { model = _options.Model, prompt, stream = false, format = "json" };
            using var response = await _http.PostAsJsonAsync("api/generate", payload, ct);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var raw = doc.RootElement.TryGetProperty("response", out var r)
                ? r.GetString() ?? string.Empty
                : string.Empty;

            if (string.IsNullOrWhiteSpace(raw))
                return await _fallback.ParseAsync(pdfText, ct);

            using var parsed = JsonDocument.Parse(raw);
            var root = parsed.RootElement;

            var supplier = root.TryGetProperty("supplierName", out var sn) ? sn.GetString() ?? "Unknown Supplier" : "Unknown Supplier";
            var nif = root.TryGetProperty("supplierNif", out var nifEl) && nifEl.ValueKind == JsonValueKind.String
                ? nifEl.GetString()
                : null;
            var total = root.TryGetProperty("totalAmount", out var tot) && tot.TryGetDecimal(out var t) ? t : 0m;
            var currency = Currency.EUR;
            if (root.TryGetProperty("currency", out var cur) && Enum.TryParse<Currency>(cur.GetString(), true, out var c))
                currency = c;

            var due = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
            if (root.TryGetProperty("dueDate", out var dueEl) && DateOnly.TryParse(dueEl.GetString(), out var d))
                due = d;

            DateOnly? issue = null;
            if (root.TryGetProperty("issueDate", out var issueEl) && DateOnly.TryParse(issueEl.GetString(), out var iss))
                issue = iss;

            var invoiceNumber = root.TryGetProperty("invoiceNumber", out var inv)
                ? inv.GetString()
                : null;
            var confidence = root.TryGetProperty("confidence", out var conf) && conf.TryGetDecimal(out var cf)
                ? Math.Clamp(cf, 0, 1)
                : 0.7m;

            var lineItems = ParseLineItems(root);

            return new ExtractedInvoice(supplier, nif, total, currency, due, issue, invoiceNumber, confidence, lineItems);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama document parse failed; using demo parser.");
            return await _fallback.ParseAsync(pdfText, ct);
        }
    }

    private static IReadOnlyList<ExtractedLineItem>? ParseLineItems(JsonElement root)
    {
        if (!root.TryGetProperty("lineItems", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return null;

        var items = new List<ExtractedLineItem>();
        foreach (var el in arr.EnumerateArray())
        {
            var desc = el.TryGetProperty("description", out var d) ? d.GetString() ?? "Item" : "Item";
            var qty = el.TryGetProperty("qty", out var q) && q.TryGetDecimal(out var qv) ? qv : 1m;
            var unit = el.TryGetProperty("unitPrice", out var u) && u.TryGetDecimal(out var uv) ? uv : 0m;
            var vat = el.TryGetProperty("vatRate", out var v) && v.TryGetDecimal(out var vv) ? vv : 23m;
            items.Add(new ExtractedLineItem(desc, qty <= 0 ? 1 : qty, unit, vat));
        }

        return items.Count == 0 ? null : items;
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
            score,
            extracted.LineItems));
    }
}

public sealed class ReviewQueue : IReviewQueue
{
    private readonly ILogger<ReviewQueue> _logger;

    public ReviewQueue(ILogger<ReviewQueue> logger) => _logger = logger;

    public Task EnqueueAsync(TenantId tenantId, Invoice invoice, Document? document, CancellationToken ct = default)
    {
        // Invoice remains PendingReview by design; persist path is the invoice row itself.
        _logger.LogInformation(
            "Review queue enqueue: tenant={TenantId} invoice={InvoiceId} status={Status} document={DocumentId} confidence={Confidence} file={FileName}",
            tenantId.Value,
            invoice.Id.Value,
            invoice.Status,
            document?.Id.Value,
            document?.Confidence.Value,
            document?.FileName);
        return Task.CompletedTask;
    }
}
