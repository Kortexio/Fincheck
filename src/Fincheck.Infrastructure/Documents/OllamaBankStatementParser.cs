using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Documents;

public sealed class OllamaBankStatementParser : IBankStatementParser
{
    private const int ChunkSize = 9000;
    private const int ChunkOverlap = 400;

    private readonly HttpClient _http;
    private readonly AiOptions _options;
    private readonly DemoBankStatementParser _fallback;
    private readonly ILogger<OllamaBankStatementParser> _logger;

    public OllamaBankStatementParser(
        HttpClient http,
        IOptions<AiOptions> options,
        DemoBankStatementParser fallback,
        ILogger<OllamaBankStatementParser> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(60, _options.TimeoutSeconds * 2));
    }

    public async Task<ExtractedBankStatement> ParseAsync(string pdfText, CancellationToken ct = default)
    {
        var text = BankStatementExtraction.Normalize(pdfText);
        var bank = BankStatementExtraction.DetectBank(text);

        // Always run deterministic parsers — often better than the model for PT layouts.
        var heuristic = await _fallback.ParseAsync(text, ct);

        ExtractedBankStatement? modelPartial = null;
        try
        {
            modelPartial = await ParseWithModelAsync(text, bank, heuristic, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama bank statement parse failed; using heuristic only.");
        }

        return MergeResults(heuristic, modelPartial, bank);
    }

    private async Task<ExtractedBankStatement?> ParseWithModelAsync(
        string text,
        string? bank,
        ExtractedBankStatement heuristic,
        CancellationToken ct)
    {
        var chunks = SplitChunks(text, ChunkSize, ChunkOverlap);
        ExtractedBankStatement? header = null;
        var currency = "EUR";
        var allLines = new List<ExtractedBankStatementLine>();
        var contextIban = heuristic.Iban;
        var contextBank = bank ?? heuristic.BankName;

        for (var i = 0; i < chunks.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var chunkResult = await CallModelAsync(
                chunks[i],
                isFirstChunk: i == 0,
                bank: contextBank,
                knownIban: contextIban,
                ct);
            if (chunkResult is null)
                continue;

            if (i == 0)
            {
                header = chunkResult;
                currency = string.IsNullOrWhiteSpace(chunkResult.CurrencyCode) ? "EUR" : chunkResult.CurrencyCode!;
                if (!string.IsNullOrWhiteSpace(chunkResult.Iban))
                    contextIban = NormalizeIban(chunkResult.Iban) ?? contextIban;
                if (!string.IsNullOrWhiteSpace(chunkResult.BankName))
                    contextBank = chunkResult.BankName;
            }

            allLines.AddRange(chunkResult.Lines);
        }

        var lines = Deduplicate(allLines);
        if (lines.Count == 0 && header is null)
            return null;

        return new ExtractedBankStatement(
            header?.AccountHint,
            contextBank,
            currency,
            header?.Confidence ?? 0.7m,
            lines,
            NormalizeIban(header?.Iban),
            header?.AccountHolderName,
            header?.HolderNif,
            header?.AddressLine,
            header?.City,
            header?.PostalCode,
            header?.Country ?? "PT",
            header?.ClosingBalance ?? lines.LastOrDefault(l => l.Balance is not null)?.Balance,
            NormalizeSwift(header?.Swift),
            LineSource: "model");
    }

    private ExtractedBankStatement MergeResults(
        ExtractedBankStatement heuristic,
        ExtractedBankStatement? model,
        string? bank)
    {
        var heurLines = heuristic.Lines?.ToList() ?? [];
        var modelLines = model?.Lines?.ToList() ?? [];

        var heurScore = BankStatementExtraction.ScoreLines(heurLines);
        var modelScore = BankStatementExtraction.ScoreLines(modelLines);

        IReadOnlyList<ExtractedBankStatementLine> chosen;
        IReadOnlyList<ExtractedBankStatementLine> other;
        string source;

        if (heurLines.Count == 0 && modelLines.Count == 0)
        {
            chosen = [];
            other = [];
            source = "none";
        }
        else if (heurLines.Count == 0)
        {
            chosen = modelLines;
            other = [];
            source = "model";
        }
        else if (modelLines.Count == 0)
        {
            chosen = heurLines;
            other = [];
            source = "heuristic";
        }
        else
        {
            var tied = Math.Abs(heurScore - modelScore) < 0.05m;
            var pickHeuristic = heurScore > modelScore
                                || (tied && BankStatementExtraction.PreferHeuristicWhenTied(bank ?? heuristic.BankName));
            if (pickHeuristic)
            {
                chosen = heurLines;
                other = modelLines;
                source = "heuristic";
            }
            else
            {
                chosen = modelLines;
                other = heurLines;
                source = "model";
            }
        }

        if (other.Count > 0)
            chosen = BankStatementExtraction.MarkDisputed(chosen, other);

        // Header: prefer regex/heuristic for IBAN/SWIFT (models hallucinate identifiers).
        var iban = heuristic.Iban ?? NormalizeIban(model?.Iban);
        var swift = heuristic.Swift ?? NormalizeSwift(model?.Swift);
        var holder = heuristic.AccountHolderName ?? model?.AccountHolderName;
        var nif = heuristic.HolderNif ?? model?.HolderNif;
        var bankName = bank ?? heuristic.BankName ?? model?.BankName;
        var accountHint = heuristic.AccountHint ?? model?.AccountHint;
        var closing = chosen.LastOrDefault(l => l.Balance is not null)?.Balance
                      ?? heuristic.ClosingBalance
                      ?? model?.ClosingBalance;

        var continuity = BankStatementExtraction.BalanceContinuity(chosen);
        var headerComplete = BankStatementExtraction.HeaderCompleteness(iban, swift, holder, nif, bankName);
        var agreement = BankStatementExtraction.LineAgreement(heurLines, modelLines);
        var confidence = Math.Clamp(
            0.4m * continuity + 0.3m * headerComplete + 0.3m * agreement,
            0m,
            1m);

        _logger.LogInformation(
            "Statement merge: source={Source} heurScore={Heur:0.00} modelScore={Model:0.00} continuity={Cont:0.00} header={Hdr:0.00} agreement={Agr:0.00} confidence={Conf:0.00} lines={Count} bank={Bank} iban={Iban}",
            source, heurScore, modelScore, continuity, headerComplete, agreement, confidence,
            chosen.Count, bankName ?? "(unknown)", iban ?? "(none)");

        return new ExtractedBankStatement(
            accountHint,
            bankName,
            heuristic.CurrencyCode ?? model?.CurrencyCode ?? "EUR",
            confidence,
            chosen,
            iban,
            holder,
            nif,
            heuristic.AddressLine ?? model?.AddressLine,
            heuristic.City ?? model?.City,
            heuristic.PostalCode ?? model?.PostalCode,
            heuristic.Country ?? model?.Country ?? "PT",
            closing,
            swift,
            source,
            continuity,
            headerComplete,
            agreement);
    }

    private async Task<ExtractedBankStatement?> CallModelAsync(
        string chunk,
        bool isFirstChunk,
        string? bank,
        string? knownIban,
        CancellationToken ct)
    {
        var prompt = BuildPrompt(chunk, isFirstChunk, bank, knownIban);
        var payload = new { model = _options.Model, prompt, stream = false, format = "json" };
        using var response = await _http.PostAsJsonAsync("api/generate", payload, ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var raw = doc.RootElement.TryGetProperty("response", out var r)
            ? r.GetString() ?? string.Empty
            : string.Empty;

        if (string.IsNullOrWhiteSpace(raw))
            return null;

        return TryParseModelJson(raw);
    }

    private static string BuildPrompt(string chunk, bool isFirstChunk, string? bank, string? knownIban)
    {
        var bankLabel = string.IsNullOrWhiteSpace(bank) ? "unknown Portuguese bank" : bank;
        var bankHints = BankSpecificHints(bank);
        var fewShot = BankFewShot(bank);

        const string headerSchema =
            """{"bankName":string|null,"accountHint":string|null,"iban":string|null,"swift":string|null,"accountHolderName":string|null,"holderNif":string|null,"addressLine":string|null,"city":string|null,"postalCode":string|null,"country":"PT","currency":"EUR","closingBalance":null|number,"confidence":0.0-1.0,"lines":[{"date":"YYYY-MM-DD","description":"...","amount":number,"balance":null|number}]}""";
        const string linesSchema =
            """{"lines":[{"date":"YYYY-MM-DD","description":"...","amount":number,"balance":null|number}]}""";

        if (isFirstChunk)
        {
            return
                "You extract Portuguese bank statement header + movements into structured JSON for a finance app.\n" +
                $"Detected bank: {bankLabel}.\n" +
                "Reply with ONLY a JSON object (no markdown):\n" +
                headerSchema + "\n\n" +
                "CRITICAL:\n" +
                "- NEVER invent IBAN, SWIFT/BIC, NIF, holder name, or amounts. If not clearly present in the text, use null.\n" +
                "- amount MUST be signed: negative = debit/outflow; positive = credit/inflow.\n" +
                "- Prefer real posted movements. IGNORE installment schedules (MENSALIDADES A PAGAR, Fracionada), marketing, headers, footers.\n" +
                "- Normalize Portuguese decimal commas to JSON numbers (e.g. -260,00 → -260.00).\n" +
                "- description: short clean merchant text, no trailing amounts.\n\n" +
                bankHints + "\n\n" +
                "Example of expected line shape for this bank:\n" +
                fewShot + "\n\n" +
                "Statement text:\n" +
                chunk;
        }

        var ibanHint = string.IsNullOrWhiteSpace(knownIban) ? "(unknown)" : knownIban;
        return
            $"Continue extracting movements from the next chunk of the SAME {bankLabel} statement.\n" +
            $"Known IBAN (do not invent another): {ibanHint}.\n" +
            "Reply with ONLY a JSON object (no markdown):\n" +
            linesSchema + "\n" +
            "Rules: signed amounts; no invented data; ignore schedules/marketing; Portuguese commas → JSON numbers.\n" +
            bankHints + "\n\n" +
            "Statement text:\n" +
            chunk;
    }

    private static string BankSpecificHints(string? bank) => bank switch
    {
        "CGD" => """
            CGD Extrato Global often concatenates dates: 2026-06-022026-06-02DESC-2,00575,74
            SWIFT/BIC is typically CGDIPTPL. Parse amount then optional running balance.
            """,
        "Millennium BCP" => """
            Millennium combined DO often looks like: 6.016.01DESC921.00 (month.day concatenated).
            Card statements: use DETALHE DOS MOVIMENTOS only.
            SWIFT/BIC is typically BCOMPTPL. IBAN may appear as PT50 0033 …
            """,
        "Santander" => """
            Santander DO: 01-0601-06DESC-260,005.022,14 (dd-MM twice, then desc, amount, balance).
            Santander card: 01/0701/07DESC3,00 €
            SWIFT/BIC is typically TOTAPTPL.
            """,
        _ => """
            Portuguese banks may concatenate date fields. Prefer ISO dates when present.
            Look for IBAN starting with PT and SWIFT/BIC labels.
            """
    };

    private static string BankFewShot(string? bank) => bank switch
    {
        "CGD" => """{"date":"2026-06-02","description":"COMPRA CONTINENTE","amount":-45.20,"balance":575.74}""",
        "Millennium BCP" => """{"date":"2026-06-01","description":"TRF MB WAY","amount":-12.50,"balance":1200.00}""",
        "Santander" => """{"date":"2026-06-01","description":"PAGAMENTO SERVICO","amount":-260.00,"balance":5022.14}""",
        _ => """{"date":"2026-06-01","description":"TRANSFERENCIA","amount":-100.00,"balance":null}"""
    };

    private static ExtractedBankStatement? TryParseModelJson(string raw)
    {
        var json = ExtractJsonObject(raw);
        if (json is null)
            return null;

        try
        {
            using var parsed = JsonDocument.Parse(json);
            var root = parsed.RootElement;

            var bank = GetString(root, "bankName");
            var accountHint = GetString(root, "accountHint");
            var currency = GetString(root, "currency") ?? "EUR";
            var confidence = root.TryGetProperty("confidence", out var conf) && conf.TryGetDecimal(out var cf)
                ? Math.Clamp(cf, 0, 1)
                : 0.7m;

            var lines = new List<ExtractedBankStatementLine>();
            if (root.TryGetProperty("lines", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in arr.EnumerateArray())
                {
                    if (!el.TryGetProperty("date", out var dateEl) || !DateOnly.TryParse(dateEl.GetString(), out var date))
                        continue;
                    if (!TryReadAmount(el, out var amount))
                        continue;
                    var desc = el.TryGetProperty("description", out var d) ? d.GetString() ?? "(extrato)" : "(extrato)";
                    if (string.IsNullOrWhiteSpace(desc))
                        desc = "(extrato)";
                    if (BankStatementExtraction.IsLikelyNoise(desc))
                        continue;

                    decimal? balance = null;
                    if (el.TryGetProperty("balance", out var bal) && bal.ValueKind != JsonValueKind.Null)
                    {
                        if (bal.ValueKind == JsonValueKind.Number && bal.TryGetDecimal(out var bv))
                            balance = bv;
                        else if (bal.ValueKind == JsonValueKind.String && decimal.TryParse(
                                     bal.GetString()?.Replace(',', '.'),
                                     NumberStyles.Number,
                                     CultureInfo.InvariantCulture,
                                     out var bs))
                            balance = bs;
                    }

                    lines.Add(new ExtractedBankStatementLine(date, desc.Trim(), amount, balance));
                }
            }

            return new ExtractedBankStatement(
                accountHint,
                bank,
                currency,
                confidence,
                lines,
                NormalizeIban(GetString(root, "iban")),
                GetString(root, "accountHolderName"),
                GetString(root, "holderNif"),
                GetString(root, "addressLine"),
                GetString(root, "city"),
                GetString(root, "postalCode"),
                GetString(root, "country") ?? "PT",
                GetDecimalOrNull(root, "closingBalance"),
                NormalizeSwift(GetString(root, "swift")),
                LineSource: "model");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static decimal? GetDecimalOrNull(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var n))
            return n;
        if (el.ValueKind == JsonValueKind.String
            && decimal.TryParse(el.GetString()?.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var s))
            return s;
        return null;
    }

    private static string? NormalizeIban(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var compact = Regex.Replace(value, @"[\s-]+", "").ToUpperInvariant();
        return compact.Length is >= 15 and <= 34 ? compact : null;
    }

    private static string? NormalizeSwift(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var compact = Regex.Replace(value, @"[\s-]+", "").ToUpperInvariant();
        return compact.Length is 8 or 11 && Regex.IsMatch(compact, @"^[A-Z]{4}[A-Z]{2}[A-Z0-9]{2}([A-Z0-9]{3})?$")
            ? compact
            : null;
    }

    private static bool TryReadAmount(JsonElement el, out decimal amount)
    {
        amount = 0;
        if (!el.TryGetProperty("amount", out var amountEl))
            return false;
        if (amountEl.ValueKind == JsonValueKind.Number && amountEl.TryGetDecimal(out amount))
            return true;
        if (amountEl.ValueKind == JsonValueKind.String)
        {
            var raw = amountEl.GetString()?.Trim().Replace("€", "", StringComparison.Ordinal).Replace(" ", "") ?? "";
            if (raw.Contains(',') && raw.Contains('.'))
                raw = raw.Replace(".", "").Replace(',', '.');
            else if (raw.Contains(','))
                raw = raw.Replace(',', '.');
            return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
        }

        return false;
    }

    private static string? ExtractJsonObject(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var start = trimmed.IndexOf('{');
            var end = trimmed.LastIndexOf('}');
            if (start >= 0 && end > start)
                return trimmed[start..(end + 1)];
        }

        if (trimmed.StartsWith('{'))
            return trimmed;

        var i = trimmed.IndexOf('{');
        var j = trimmed.LastIndexOf('}');
        return i >= 0 && j > i ? trimmed[i..(j + 1)] : null;
    }

    private static List<string> SplitChunks(string text, int size, int overlap)
    {
        var cleaned = Regex.Replace(text ?? string.Empty, @"[ \t]+", " ").Trim();
        if (cleaned.Length <= size)
            return [cleaned];

        var chunks = new List<string>();
        var pos = 0;
        while (pos < cleaned.Length)
        {
            var len = Math.Min(size, cleaned.Length - pos);
            chunks.Add(cleaned.Substring(pos, len));
            if (pos + len >= cleaned.Length)
                break;
            pos += Math.Max(1, size - overlap);
        }

        return chunks;
    }

    private static List<ExtractedBankStatementLine> Deduplicate(IEnumerable<ExtractedBankStatementLine> lines) =>
        lines
            .GroupBy(l => BankStatementExtraction.LineKey(l))
            .Select(g => g.First())
            .OrderBy(l => l.Date)
            .ThenBy(l => l.Description)
            .ToList();
}
