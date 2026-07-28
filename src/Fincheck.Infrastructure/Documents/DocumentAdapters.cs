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
            return Task.FromResult(BankStatementExtraction.Normalize(text));

        if (!string.IsNullOrWhiteSpace(_options.TessDataPath) && Directory.Exists(_options.TessDataPath))
        {
            try
            {
                var ocr = TryOcr(pdfContent);
                if (!string.IsNullOrWhiteSpace(ocr) && ocr.Trim().Length > text.Trim().Length)
                    return Task.FromResult(BankStatementExtraction.Normalize(ocr));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Tesseract OCR failed; keeping PdfPig text.");
            }
        }

        if (string.IsNullOrWhiteSpace(text))
            text = Encoding.UTF8.GetString(pdfContent);

        return Task.FromResult(BankStatementExtraction.Normalize(text));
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
        // on raw bytes (works for image-like payloads / demo scans). Prefer Portuguese + English.
        var langs = ResolveOcrLanguages();
        using var engine = new TesseractEngine(_options.TessDataPath, langs, EngineMode.Default);
        using var img = Pix.LoadFromMemory(pdfContent);
        using var page = engine.Process(img);
        return page.GetText() ?? string.Empty;
    }

    private string ResolveOcrLanguages()
    {
        var path = _options.TessDataPath ?? string.Empty;
        var hasPor = File.Exists(Path.Combine(path, "por.traineddata"));
        var hasEng = File.Exists(Path.Combine(path, "eng.traineddata"));
        if (hasPor && hasEng)
            return "por+eng";
        if (hasPor)
            return "por";
        return "eng";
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
                     @"ITEM\s+(.+?)\s*\|\s*(\d+[.,]?\d*)\s*[xXÃ—]\s*(\d+[.,]\d{2})\s*@\s*(\d+[.,]?\d*)%?",
                     RegexOptions.IgnoreCase))
        {
            var qty = ParseDecimal(m.Groups[2].Value) ?? 1m;
            var unit = ParseDecimal(m.Groups[3].Value) ?? 0m;
            var vat = ParseDecimal(m.Groups[4].Value) ?? 23m;
            items.Add(new ExtractedLineItem(m.Groups[1].Value.Trim(), qty, unit, vat));
        }

        if (items.Count == 0 && pdfText.Contains("Demo", StringComparison.OrdinalIgnoreCase))
        {
            items.Add(new ExtractedLineItem("ServiÃ§o de demonstraÃ§Ã£o", 1, 100m, 23m));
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

public sealed class DemoBankStatementParser : IBankStatementParser
{
    public Task<ExtractedBankStatement> ParseAsync(string pdfText, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        pdfText = BankStatementExtraction.Normalize(pdfText);

        var lines = new List<ExtractedBankStatementLine>();

        // Optional embedded JSON for demos/tests: STATEMENT_LINES:[...]
        var jsonMatch = Regex.Match(pdfText, @"STATEMENT_LINES:\s*(\[[\s\S]*?\])", RegexOptions.IgnoreCase);
        if (jsonMatch.Success)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<StatementLineJson>>(jsonMatch.Groups[1].Value);
                if (parsed is { Count: > 0 })
                {
                    foreach (var row in parsed)
                    {
                        if (!DateOnly.TryParse(row.Date, out var date))
                            continue;
                        lines.Add(new ExtractedBankStatementLine(
                            date,
                            string.IsNullOrWhiteSpace(row.Description) ? "(extrato)" : row.Description.Trim(),
                            row.Amount,
                            row.Balance));
                    }
                }
            }
            catch
            {
                // fall through
            }
        }

        if (lines.Count == 0)
            lines.AddRange(ParseCgd(pdfText));
        if (lines.Count == 0)
            lines.AddRange(ParseSantanderAccount(pdfText));
        if (lines.Count == 0)
            lines.AddRange(ParseSantanderCard(pdfText));
        if (lines.Count == 0)
            lines.AddRange(ParseMillenniumCardMovements(pdfText));
        if (lines.Count == 0)
            lines.AddRange(ParseMillenniumCombined(pdfText));
        if (lines.Count == 0)
            lines.AddRange(ParseGenericSpaced(pdfText));

        // Sem inventar movimentos falsos: se não houver linhas, devolve lista vazia
        // para o comando de import falhar com mensagem clara.
        lines = lines
            .GroupBy(l => $"{l.Date:O}|{NormalizeDesc(l.Description)}|{l.Amount:0.00}")
            .Select(g => g.First())
            .OrderBy(l => l.Date)
            .ThenBy(l => l.Description)
            .ToList();

        var bank = BankStatementExtraction.DetectBank(pdfText) ?? DetectBank(pdfText);
        var currency = pdfText.Contains("USD", StringComparison.OrdinalIgnoreCase) ? "USD" : "EUR";
        var header = ExtractHeader(pdfText);
        var closing = lines.LastOrDefault(l => l.Balance is not null)?.Balance ?? header.ClosingBalance;
        var continuity = BankStatementExtraction.BalanceContinuity(lines);
        var headerComplete = BankStatementExtraction.HeaderCompleteness(
            header.Iban, header.Swift, header.AccountHolderName, header.HolderNif, bank);
        var confidence = Math.Clamp(
            0.4m * continuity + 0.3m * headerComplete + 0.3m * BankStatementExtraction.ScoreLines(lines),
            0m,
            1m);

        return Task.FromResult(new ExtractedBankStatement(
            header.AccountHint ?? DetectAccountHint(pdfText),
            bank,
            currency,
            confidence,
            lines,
            header.Iban,
            header.AccountHolderName,
            header.HolderNif,
            header.AddressLine,
            header.City,
            header.PostalCode,
            header.Country ?? "PT",
            closing,
            header.Swift,
            LineSource: "heuristic",
            BalanceContinuity: continuity,
            HeaderCompleteness: headerComplete,
            LineAgreement: 1m));
    }

    private static StatementHeader ExtractHeader(string text)
    {
        // Flatten whitespace so IBANs split across lines still match.
        var flat = Regex.Replace(text, @"\s+", " ");

        string? iban = null;
        var ibanMatch = Regex.Match(
            flat,
            @"\b(PT\s?\d{2}(?:[\s-]?\d{4}){5}[\s-]?\d)\b",
            RegexOptions.IgnoreCase);
        if (!ibanMatch.Success)
        {
            // Compact IBAN without grouping spaces: PT + 23 digits.
            ibanMatch = Regex.Match(flat, @"\b(PT\d{23})\b", RegexOptions.IgnoreCase);
        }

        if (ibanMatch.Success)
            iban = Regex.Replace(ibanMatch.Value, @"[\s-]+", "").ToUpperInvariant();

        // NIB (21 digits) â†’ IBAN when IBAN missing (PT + check + NIB).
        if (iban is null)
        {
            var nibMatch = Regex.Match(
                flat,
                @"(?:NIB)[:\s#]*(\d{4}[\s.]?\d{4}[\s.]?\d{11}[\s.]?\d{2}|\d{21})\b",
                RegexOptions.IgnoreCase);
            if (!nibMatch.Success)
            {
                // CGD style: CONTA EXTRACTO 0373.012581.930 (bank.branch+account.check truncated variants)
                nibMatch = Regex.Match(
                    flat,
                    @"CONTA[:\s]+(?:EXTRACTO\s+)?(\d{4})[.\s]?(\d{6,11})[.\s]?(\d{2,3})",
                    RegexOptions.IgnoreCase);
                if (nibMatch.Success)
                {
                    var digits = Regex.Replace(
                        nibMatch.Groups[1].Value + nibMatch.Groups[2].Value + nibMatch.Groups[3].Value,
                        @"\D",
                        "");
                    if (digits.Length >= 15)
                        iban = TryIbanFromNib(digits.PadRight(21, '0')[..21]);
                }
            }
            else
            {
                var nib = Regex.Replace(nibMatch.Groups[1].Value, @"\D", "");
                if (nib.Length == 21)
                    iban = TryIbanFromNib(nib);
            }
        }

        // Millennium / generic: CONTA: 45504578988
        string? contaHint = null;
        var contaMatch = Regex.Match(flat, @"CONTA[:\s]+(\d{6,14})\b", RegexOptions.IgnoreCase);
        if (contaMatch.Success)
            contaHint = contaMatch.Groups[1].Value;

        string? nif = null;
        var nifMatch = Regex.Match(
            flat,
            @"(?:NIF|N\.?I\.?F\.?|Contribuinte)[:\s]*(\d{9})\b",
            RegexOptions.IgnoreCase);
        if (nifMatch.Success)
            nif = nifMatch.Groups[1].Value;

        string? holder = null;
        foreach (Match m in Regex.Matches(
                     flat,
                     @"(?:Titular|Cliente|Nome|Account\s*Holder|Raz[aÃ£]o\s*Social)[:\s]+([A-Za-zÃ€-Ã¿0-9 .,&'\-]{5,80})",
                     RegexOptions.IgnoreCase))
        {
            var candidate = Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim();
            if (!IsNoise(candidate) && !candidate.Contains("IBAN", StringComparison.OrdinalIgnoreCase))
            {
                holder = candidate;
                break;
            }
        }

        // CGD letters often put the holder alone after "Exmo/a Senhor/a"
        if (holder is null)
        {
            var exmo = Regex.Match(
                flat,
                @"Exmo/?a?\s+Senhor/?a?\s+([A-ZÃ€-Ã][A-Za-zÃ€-Ã¿ ]{8,60})",
                RegexOptions.IgnoreCase);
            if (exmo.Success)
                holder = Regex.Replace(exmo.Groups[1].Value, @"\s+", " ").Trim();
        }

        string? postal = null;
        string? city = null;
        string? address = null;
        var addrMatch = Regex.Match(
            flat,
            @"(\d{4}-\d{3})\s+([A-Za-zÃ€-Ã¿ ]{3,40})",
            RegexOptions.IgnoreCase);
        if (addrMatch.Success)
        {
            postal = addrMatch.Groups[1].Value;
            city = addrMatch.Groups[2].Value.Trim();
        }

        var streetMatch = Regex.Match(
            flat,
            @"(?:Morada|Endere[cÃ§]o)[:\s]+(.{8,120}?)(?:\d{4}-\d{3}|NIF|IBAN|$)",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (streetMatch.Success)
            address = Regex.Replace(streetMatch.Groups[1].Value, @"\s+", " ").Trim().Trim(',', ' ');

        string? swift = null;
        var swiftMatch = Regex.Match(
            flat,
            @"(?:SWIFT\s*/?\s*BIC|SWIFT|BIC)[:\s#]*([A-Z]{4}[A-Z]{2}[A-Z0-9]{2}(?:[A-Z0-9]{3})?)\b",
            RegexOptions.IgnoreCase);
        if (swiftMatch.Success)
            swift = swiftMatch.Groups[1].Value.ToUpperInvariant();
        else
        {
            // Standalone Portuguese BIC (e.g. CGDIPTPL, BCOMPTPL, TOTAPTPL)
            var bicLike = Regex.Match(flat, @"\b([A-Z]{4}PT[A-Z0-9]{2}(?:[A-Z0-9]{3})?)\b");
            if (bicLike.Success)
                swift = bicLike.Groups[1].Value;
        }

        return new StatementHeader(
            iban ?? contaHint ?? DetectAccountHint(text),
            iban,
            holder,
            nif,
            address,
            city,
            postal,
            "PT",
            null,
            swift);
    }

    /// <summary>Build PT IBAN from a 21-digit NIB (mod-97 check digits).</summary>
    private static string? TryIbanFromNib(string nib21)
    {
        if (nib21.Length != 21 || !Regex.IsMatch(nib21, @"^\d{21}$"))
            return null;

        // IBAN check: rearrange (NIB + "PT00") as digits, mod 97 â†’ check = 98 - result.
        var rearranged = nib21 + "292900"; // P=25, T=29 â†’ 2929, +00
        var rem = 0;
        foreach (var ch in rearranged)
            rem = (rem * 10 + (ch - '0')) % 97;
        var check = 98 - rem;
        return $"PT{check:00}{nib21}";
    }

    private readonly record struct StatementHeader(
        string? AccountHint,
        string? Iban,
        string? AccountHolderName,
        string? HolderNif,
        string? AddressLine,
        string? City,
        string? PostalCode,
        string? Country,
        decimal? ClosingBalance,
        string? Swift);

    /// <summary>CGD Extrato Global: 2026-06-022026-06-02DESC-2,00575,74</summary>
    private static IEnumerable<ExtractedBankStatementLine> ParseCgd(string text)
    {
        if (!text.Contains("Caixa Geral de DepÃ³sitos", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("Extrato Global", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("CGDIPTPL", StringComparison.OrdinalIgnoreCase))
            yield break;

        foreach (Match m in Regex.Matches(
                     text,
                     @"(\d{4}-\d{2}-\d{2})(\d{4}-\d{2}-\d{2})(.+?)([+-]?\d{1,3}(?:\.\d{3})*,\d{2})(\d{1,3}(?:\.\d{3})*,\d{2})?",
                     RegexOptions.CultureInvariant))
        {
            if (!DateOnly.TryParse(m.Groups[1].Value, out var date))
                continue;
            if (!TryParseAmountEu(m.Groups[4].Value, out var amount))
                continue;

            var desc = CleanDesc(m.Groups[3].Value);
            if (IsNoise(desc))
                continue;

            decimal? bal = null;
            if (m.Groups[5].Success && TryParseAmountEu(m.Groups[5].Value, out var b))
                bal = b;

            // CGD shows signed amounts already (- for debit).
            yield return new ExtractedBankStatementLine(date, desc, amount, bal);
        }
    }

    /// <summary>Santander conta Ã  ordem: 01-0601-06DESC-260,005.022,14</summary>
    private static IEnumerable<ExtractedBankStatementLine> ParseSantanderAccount(string text)
    {
        if (!text.Contains("SANTANDER", StringComparison.OrdinalIgnoreCase))
            yield break;
        if (!text.Contains("Detalhe de Movimentos da Conta", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("Extrato Consolidado", StringComparison.OrdinalIgnoreCase))
            yield break;

        // Prefer DO movements section when present.
        var section = text;
        var idx = text.IndexOf("Detalhe de Movimentos da Conta", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
            section = text[idx..];

        foreach (Match m in Regex.Matches(
                     section,
                     @"(\d{2})-(\d{2})(\d{2})-(\d{2})(.+?)([+-]?\d{1,3}(?:\.\d{3})*,\d{2})(\d{1,3}(?:\.\d{3})*,\d{2})?",
                     RegexOptions.CultureInvariant))
        {
            // dd-MM dd-MM without year â€” use statement year from period or current.
            var year = DetectYear(text) ?? DateTime.UtcNow.Year;
            if (!DateOnly.TryParse($"{year}-{m.Groups[2].Value}-{m.Groups[1].Value}", out var date)
                && !TryBuildDayMonth(m.Groups[1].Value, m.Groups[2].Value, year, out date))
                continue;

            if (!TryParseAmountEu(m.Groups[6].Value, out var amount))
                continue;

            var desc = CleanDesc(m.Groups[5].Value);
            if (IsNoise(desc) || desc.Contains("Saldo Inicial", StringComparison.OrdinalIgnoreCase))
                continue;

            decimal? bal = null;
            if (m.Groups[7].Success && TryParseAmountEu(m.Groups[7].Value, out var b))
                bal = b;

            yield return new ExtractedBankStatementLine(date, desc, amount, bal);
        }
    }

    /// <summary>Santander cartÃ£o: 01/0701/07DESC3,00 â‚¬ / -0,75 â‚¬</summary>
    private static IEnumerable<ExtractedBankStatementLine> ParseSantanderCard(string text)
    {
        if (!text.Contains("CARTAO DE CREDITO SANTANDER", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("CartÃ£o de CrÃ©dito", StringComparison.OrdinalIgnoreCase))
            yield break;
        if (!text.Contains("SANTANDER", StringComparison.OrdinalIgnoreCase))
            yield break;
        // Skip if this is mainly the DO consolidated extract.
        if (text.Contains("Extrato Consolidado", StringComparison.OrdinalIgnoreCase)
            && text.Contains("Detalhe de Movimentos da Conta", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("DETALHE DE MOVIMENTOS", StringComparison.OrdinalIgnoreCase))
            yield break;

        var year = DetectYear(text) ?? DateTime.UtcNow.Year;
        foreach (Match m in Regex.Matches(
                     text,
                     @"(\d{2})/(\d{2})(\d{2})/(\d{2})(.+?)([+-]?\d{1,3}(?:\.\d{3})*,\d{2})\s*â‚¬",
                     RegexOptions.CultureInvariant))
        {
            if (!TryBuildDayMonth(m.Groups[1].Value, m.Groups[2].Value, year, out var date))
                continue;
            if (!TryParseAmountEu(m.Groups[6].Value, out var amount))
                continue;

            var desc = CleanDesc(m.Groups[5].Value);
            if (IsNoise(desc) || desc.Contains("Saldo Anterior", StringComparison.OrdinalIgnoreCase))
                continue;

            // Card: purchases are typically debits (negative for cashflow). Credits (payments/bonif) stay signed.
            if (amount > 0
                && !desc.Contains("PAG.", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("BONIF", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("CRED", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("PAGAMENTO", StringComparison.OrdinalIgnoreCase))
            {
                amount = -amount;
            }

            yield return new ExtractedBankStatementLine(date, desc, amount);
        }
    }

    /// <summary>Millennium cartÃ£o â€” secÃ§Ã£o DETALHE DOS MOVIMENTOS.</summary>
    private static IEnumerable<ExtractedBankStatementLine> ParseMillenniumCardMovements(string text)
    {
        if (!text.Contains("millenniumbcp", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("Banco Comercial PortuguÃªs", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("EXTRATO CLASSIC", StringComparison.OrdinalIgnoreCase))
            yield break;

        var idx = text.IndexOf("DETALHE DOS MOVIMENTOS", StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            yield break;

        var section = text[idx..];
        // Stop before FX appendix if present.
        var stop = section.IndexOf("TRANSAÃ‡Ã•ES EM MOEDA DIFERENTE", StringComparison.OrdinalIgnoreCase);
        if (stop > 0)
            section = section[..stop];

        foreach (Match m in Regex.Matches(
                     section,
                     @"(\d{4}/\d{2}/\d{2})(\d{4}/\d{2}/\d{2})(.+?)(\d{1,3}(?:[.\s]\d{3})*\.\d{2})",
                     RegexOptions.CultureInvariant))
        {
            if (!TryParseDate(m.Groups[1].Value, out var date))
                continue;
            if (!TryParseAmountEu(m.Groups[4].Value.Replace(" ", ""), out var amount))
                continue;

            var desc = CleanDesc(m.Groups[3].Value);
            // Strip trailing network codes like VIS/MB and installment markers.
            desc = Regex.Replace(desc, @"(Fracionada\s*x\d+|VIS|MB)$", "", RegexOptions.IgnoreCase).Trim();
            if (IsNoise(desc))
                continue;

            var isCredit = desc.Contains("PAGAMENTO", StringComparison.OrdinalIgnoreCase)
                           || desc.StartsWith('>');
            if (!isCredit)
                amount = -Math.Abs(amount);
            else
                amount = Math.Abs(amount);

            yield return new ExtractedBankStatementLine(date, desc.TrimStart('>', ' '), amount);
        }
    }

    /// <summary>Millennium extrato combinado DO: 6.016.01DESC921.003 168.28</summary>
    private static IEnumerable<ExtractedBankStatementLine> ParseMillenniumCombined(string text)
    {
        if (!text.Contains("EXTRATO COMBINADO", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("CONTA MILLENNIUM", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("BCOMPTPL", StringComparison.OrdinalIgnoreCase))
            yield break;

        var year = DetectYear(text) ?? DateTime.UtcNow.Year;
        var idx = text.IndexOf("DATALANC", StringComparison.OrdinalIgnoreCase);
        var section = idx >= 0 ? text[idx..] : text;

        foreach (Match m in Regex.Matches(
                     section,
                     @"(\d{1,2}\.\d{2})(\d{1,2}\.\d{2})(.+?)(\d{1,3}(?:\s\d{3})*\.\d{2})(\d{1,3}(?:\s\d{3})*\.\d{2})?",
                     RegexOptions.CultureInvariant))
        {
            var d1 = m.Groups[1].Value.Split('.');
            if (d1.Length != 2)
                continue;
            if (!TryBuildDayMonth(d1[1], d1[0], year, out var date)
                && !TryBuildDayMonth(d1[0], d1[1], year, out date))
            {
                // Millennium uses D.MM or M.DD? Looking at samples: 6.01 = June 1 â†’ M.DD
                if (!int.TryParse(d1[0], out var month) || !int.TryParse(d1[1], out var day))
                    continue;
                try { date = new DateOnly(year, month, day); }
                catch { continue; }
            }

            if (!TryParseAmountEu(m.Groups[4].Value.Replace(" ", ""), out var amount))
                continue;

            var desc = CleanDesc(m.Groups[3].Value);
            if (IsNoise(desc) || desc.Contains("SALDO INICIAL", StringComparison.OrdinalIgnoreCase))
                continue;

            // Credits typically: TRF. P/O, REEMBOLSO, etc. Debits: COMPRA, PAG, DD, COMISSAO
            var isCredit = desc.Contains("TRF. P/O", StringComparison.OrdinalIgnoreCase)
                           || desc.Contains("REEMBOLSO", StringComparison.OrdinalIgnoreCase)
                           || desc.Contains("CLASS - REEM", StringComparison.OrdinalIgnoreCase)
                           || desc.Contains("SALARIO", StringComparison.OrdinalIgnoreCase)
                           || desc.Contains("ORD. CRED", StringComparison.OrdinalIgnoreCase);
            amount = isCredit ? Math.Abs(amount) : -Math.Abs(amount);

            decimal? bal = null;
            if (m.Groups[5].Success && TryParseAmountEu(m.Groups[5].Value.Replace(" ", ""), out var b))
                bal = b;

            yield return new ExtractedBankStatementLine(date, desc, amount, bal);
        }
    }

    private static IEnumerable<ExtractedBankStatementLine> ParseGenericSpaced(string text)
    {
        foreach (Match m in Regex.Matches(
                     text,
                     @"(\d{1,2}[./-]\d{1,2}[./-]\d{2,4}|\d{4}-\d{2}-\d{2})\s+(.+?)\s+([+-]?\d{1,3}(?:[.\s]\d{3})*[.,]\d{2}|\d+[.,]\d{2})\b",
                     RegexOptions.Multiline))
        {
            if (!TryParseDate(m.Groups[1].Value, out var date))
                continue;
            if (!TryParseAmountEu(m.Groups[3].Value, out var amount))
                continue;
            var desc = CleanDesc(m.Groups[2].Value);
            if (IsNoise(desc))
                continue;
            yield return new ExtractedBankStatementLine(date, desc, amount);
        }
    }

    private static string? DetectBank(string text)
    {
        if (text.Contains("SANTANDER", StringComparison.OrdinalIgnoreCase))
            return "Santander";
        if (text.Contains("Caixa Geral de DepÃ³sitos", StringComparison.OrdinalIgnoreCase)
            || text.Contains("CGDIPTPL", StringComparison.OrdinalIgnoreCase))
            return "CGD";
        if (text.Contains("millennium", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Banco Comercial PortuguÃªs", StringComparison.OrdinalIgnoreCase)
            || text.Contains("BCOMPTPL", StringComparison.OrdinalIgnoreCase))
            return "Millennium BCP";
        return null;
    }

    private static string? DetectAccountHint(string text)
    {
        var flat = Regex.Replace(text, @"\s+", " ");
        var iban = Regex.Match(flat, @"\b(PT\s?\d{2}(?:[\s-]?\d{4}){5}[\s-]?\d)\b", RegexOptions.IgnoreCase);
        if (!iban.Success)
            iban = Regex.Match(flat, @"\b(PT\d{23})\b", RegexOptions.IgnoreCase);
        if (iban.Success)
            return Regex.Replace(iban.Value, @"[\s-]+", "").ToUpperInvariant();
        var conta = Regex.Match(flat, @"CONTA[:\s]+(\d{6,14})", RegexOptions.IgnoreCase);
        return conta.Success ? conta.Groups[1].Value : null;
    }

    private static int? DetectYear(string text)
    {
        var m = Regex.Match(text, @"20\d{2}");
        return m.Success && int.TryParse(m.Value, out var y) ? y : null;
    }

    private static bool TryBuildDayMonth(string day, string month, int year, out DateOnly date)
    {
        date = default;
        if (!int.TryParse(day, out var d) || !int.TryParse(month, out var m))
            return false;
        try
        {
            date = new DateOnly(year, m, d);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string CleanDesc(string value)
    {
        var desc = Regex.Replace(value, @"\s+", " ").Trim();
        desc = Regex.Replace(desc, @"^(Data\s*Valor|Descritivo|DÃ©bito|CrÃ©dito|Saldo|Rede)+", "", RegexOptions.IgnoreCase).Trim();
        return desc;
    }

    private static string NormalizeDesc(string value) =>
        Regex.Replace(value, @"\s+", " ").Trim().ToUpperInvariant();

    private static bool IsNoise(string desc)
    {
        if (string.IsNullOrWhiteSpace(desc) || desc.Length < 3)
            return true;
        return Regex.IsMatch(desc, @"^(saldo|balance|total|iban|conta|moeda|pÃ¡gina|pag\.|resumo|data)\b", RegexOptions.IgnoreCase);
    }

    private static bool TryParseDate(string raw, out DateOnly date)
    {
        date = default;
        string[] formats =
        [
            "yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy",
            "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yy", "d/M/yy"
        ];
        return DateOnly.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
               || DateOnly.TryParse(raw, new CultureInfo("pt-PT"), out date)
               || DateOnly.TryParse(raw, CultureInfo.InvariantCulture, out date);
    }

    private static bool TryParseAmountEu(string raw, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var cleaned = raw.Trim().Trim('"').Replace("â‚¬", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
        if (cleaned.Contains(',') && cleaned.Contains('.'))
        {
            // 1.234,56 or 5.022,14
            cleaned = cleaned.Replace(".", "", StringComparison.Ordinal).Replace(',', '.');
        }
        else if (cleaned.Contains(',') && !cleaned.Contains('.'))
        {
            cleaned = cleaned.Replace(',', '.');
        }
        // else: 921.00 already invariant

        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private sealed class StatementLineJson
    {
        public string? Date { get; set; }
        public string? Description { get; set; }
        public decimal Amount { get; set; }
        public decimal? Balance { get; set; }
    }
}

