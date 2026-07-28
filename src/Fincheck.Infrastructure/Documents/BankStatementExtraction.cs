using System.Globalization;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions.Models;

namespace Fincheck.Infrastructure.Documents;

/// <summary>Shared text prep, bank detection and quality scoring for statement extraction.</summary>
internal static partial class BankStatementExtraction
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var t = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

        // Split concatenated ISO dates: 2026-06-022026-06-02 → two dates
        t = IsoDatePair().Replace(t, "$1 $2");
        // Split concatenated dd-MM / dd/MM pairs often seen in Santander layouts
        t = DayMonthPairDash().Replace(t, "$1 $2");
        t = DayMonthPairSlash().Replace(t, "$1 $2");

        t = Regex.Replace(t, @"[ \t]+", " ");
        t = Regex.Replace(t, @"\n{3,}", "\n\n");
        return t.Trim();
    }

    public static string? DetectBank(string text)
    {
        if (text.Contains("SANTANDER", StringComparison.OrdinalIgnoreCase)
            || text.Contains("TOTAPTPL", StringComparison.OrdinalIgnoreCase))
            return "Santander";
        if (text.Contains("Caixa Geral de Depósitos", StringComparison.OrdinalIgnoreCase)
            || text.Contains("CGDIPTPL", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Extrato Global", StringComparison.OrdinalIgnoreCase))
            return "CGD";
        if (text.Contains("millennium", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Banco Comercial Português", StringComparison.OrdinalIgnoreCase)
            || text.Contains("BCOMPTPL", StringComparison.OrdinalIgnoreCase))
            return "Millennium BCP";
        return null;
    }

    public static bool PreferHeuristicWhenTied(string? bank) =>
        bank is "CGD" or "Millennium BCP";

    public static decimal ScoreLines(IReadOnlyList<ExtractedBankStatementLine> lines)
    {
        if (lines.Count == 0)
            return 0m;

        var continuity = BalanceContinuity(lines);
        var noiseRatio = lines.Count(IsLikelyNoise) / (decimal)lines.Count;
        var withBalance = lines.Count(l => l.Balance is not null) / (decimal)lines.Count;
        var spanOk = DateSpanScore(lines);

        return Math.Clamp(
            0.45m * continuity + 0.25m * (1m - noiseRatio) + 0.15m * withBalance + 0.15m * spanOk,
            0m,
            1m);
    }

    public static decimal BalanceContinuity(IReadOnlyList<ExtractedBankStatementLine> lines)
    {
        var withBal = lines.Where(l => l.Balance is not null).OrderBy(l => l.Date).ThenBy(l => l.Description).ToList();
        if (withBal.Count < 2)
            return withBal.Count == 1 ? 0.55m : 0.35m;

        var ok = 0;
        var checks = 0;
        for (var i = 1; i < withBal.Count; i++)
        {
            var prev = withBal[i - 1];
            var cur = withBal[i];
            if (prev.Balance is null || cur.Balance is null)
                continue;
            checks++;
            var expected = prev.Balance.Value + cur.Amount;
            if (Math.Abs(expected - cur.Balance.Value) <= 0.05m)
                ok++;
        }

        return checks == 0 ? 0.4m : ok / (decimal)checks;
    }

    public static decimal HeaderCompleteness(
        string? iban,
        string? swift,
        string? holder,
        string? nif,
        string? bankName)
    {
        var score = 0m;
        if (!string.IsNullOrWhiteSpace(iban)) score += 0.35m;
        if (!string.IsNullOrWhiteSpace(swift)) score += 0.2m;
        if (!string.IsNullOrWhiteSpace(holder)) score += 0.2m;
        if (!string.IsNullOrWhiteSpace(nif)) score += 0.15m;
        if (!string.IsNullOrWhiteSpace(bankName)) score += 0.1m;
        return Math.Clamp(score, 0m, 1m);
    }

    public static decimal LineAgreement(
        IReadOnlyList<ExtractedBankStatementLine> a,
        IReadOnlyList<ExtractedBankStatementLine> b)
    {
        if (a.Count == 0 && b.Count == 0)
            return 0.5m;
        if (a.Count == 0 || b.Count == 0)
            return 0.45m;

        var keysB = b.Select(LineKey).ToHashSet(StringComparer.Ordinal);
        var match = a.Count(l => keysB.Contains(LineKey(l)));
        return match / (decimal)Math.Max(a.Count, b.Count);
    }

    public static IReadOnlyList<ExtractedBankStatementLine> MarkDisputed(
        IReadOnlyList<ExtractedBankStatementLine> chosen,
        IReadOnlyList<ExtractedBankStatementLine> other)
    {
        if (chosen.Count == 0 || other.Count == 0)
            return chosen;

        var otherByDate = other.GroupBy(l => l.Date).ToDictionary(g => g.Key, g => g.ToList());
        var result = new List<ExtractedBankStatementLine>(chosen.Count);

        foreach (var line in chosen)
        {
            if (!otherByDate.TryGetValue(line.Date, out var peers) || peers.Count == 0)
            {
                // Present only in chosen source — mild suspicion when other source had data.
                result.Add(line with { Suspect = true });
                continue;
            }

            var amountMatch = peers.Any(p => Math.Abs(p.Amount - line.Amount) <= 0.01m);
            if (amountMatch)
            {
                result.Add(line with { Suspect = false });
                continue;
            }

            // Same date exists in other source but amount differs.
            result.Add(line with { Suspect = true });
        }

        return result;
    }

    public static string LineKey(ExtractedBankStatementLine l) =>
        $"{l.Date:O}|{NormalizeDesc(l.Description)}|{l.Amount.ToString("0.00", CultureInfo.InvariantCulture)}";

    public static string NormalizeDesc(string description) =>
        Regex.Replace(description ?? string.Empty, @"\s+", " ").Trim().ToUpperInvariant();

    public static bool IsLikelyNoise(ExtractedBankStatementLine line) =>
        IsLikelyNoise(line.Description);

    public static bool IsLikelyNoise(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return true;
        return NoisePattern().IsMatch(description);
    }

    private static decimal DateSpanScore(IReadOnlyList<ExtractedBankStatementLine> lines)
    {
        if (lines.Count < 2)
            return 0.5m;
        var min = lines.Min(l => l.Date);
        var max = lines.Max(l => l.Date);
        var days = max.DayNumber - min.DayNumber;
        // Typical monthly statement: 1–45 days
        if (days is >= 0 and <= 45)
            return 1m;
        if (days <= 95)
            return 0.7m;
        return 0.4m;
    }

    [GeneratedRegex(@"(\d{4}-\d{2}-\d{2})(\d{4}-\d{2}-\d{2})")]
    private static partial Regex IsoDatePair();

    [GeneratedRegex(@"(\d{2}-\d{2})(\d{2}-\d{2})(?!\d)")]
    private static partial Regex DayMonthPairDash();

    [GeneratedRegex(@"(\d{2}/\d{2})(\d{2}/\d{2})")]
    private static partial Regex DayMonthPairSlash();

    [GeneratedRegex(
        @"^(saldo|balance|total|iban|conta|moeda|página|pag\.|resumo|data|mensalidade|fracionada)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoisePattern();
}
