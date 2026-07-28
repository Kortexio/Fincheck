using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.AI;

public sealed class DemoAiInsightGenerator : IAiInsightGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly IBankTransactionRepository _transactions;
    private readonly IBankAccountRepository _accounts;
    private readonly ISupplierRepository _suppliers;
    private readonly IInvoiceRepository _invoices;
    private readonly ICategoryRepository _categories;

    public DemoAiInsightGenerator(
        IBankTransactionRepository transactions,
        IBankAccountRepository accounts,
        ISupplierRepository suppliers,
        IInvoiceRepository invoices,
        ICategoryRepository categories)
    {
        _transactions = transactions;
        _accounts = accounts;
        _suppliers = suppliers;
        _invoices = invoices;
        _categories = categories;
    }

    public async Task<FinancialBriefing> GenerateWeeklyBriefingAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddDays(-7);
        var txs = await _transactions.ListByPeriodAsync(tenantId, start, end, ct);
        var expenses = txs.Where(t => t.Amount.Amount < 0).Sum(t => Math.Abs(t.Amount.Amount));
        var income = txs.Where(t => t.Amount.Amount > 0).Sum(t => t.Amount.Amount);
        var net = income - expenses;
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var pending = await _invoices.ListAsync(tenantId, InvoiceStatus.Approved, null, ct);
        var pendingDue = pending.Where(i => i.DueDate <= end.AddDays(14)).ToList();
        var topCats = await BuildTopCategoriesAsync(tenantId, txs.Where(t => t.Amount.Amount < 0).ToList(), ct);

        var facts = new WeeklyBriefingFacts(
            start, end, income, expenses, net, txs.Count, balance,
            pendingDue.Count, pendingDue.Sum(i => i.Total.Amount), topCats);
        var factsJson = JsonSerializer.Serialize(facts, JsonOptions);

        var highlights = new List<string>
        {
            $"Movimento líquido: {net:0.00} EUR",
            $"Saldo total contas: {balance:0.00} EUR",
            txs.Count == 0
                ? "Sem movimentos no período."
                : $"{txs.Count} movimentos ({txs.Count(t => t.Amount.Amount < 0)} débitos)."
        };
        if (pendingDue.Count > 0)
            highlights.Add($"{pendingDue.Count} fatura(s) aprovada(s) a vencer em 14 dias ({pendingDue.Sum(i => i.Total.Amount):0.00} EUR).");
        foreach (var c in topCats.Take(3))
            highlights.Add($"Despesa {c.CategoryName}: {c.Amount:0.00} EUR");

        var confidence = txs.Count >= 5 ? 85m : txs.Count >= 1 ? 70m : 55m;
        return new FinancialBriefing(
            "Briefing financeiro semanal",
            $"Nos últimos 7 dias: receitas {income:0.00} EUR, despesas {expenses:0.00} EUR (líquido {net:0.00} EUR) em {txs.Count} movimentos.",
            start,
            end,
            highlights,
            confidence,
            factsJson);
    }

    public async Task<IReadOnlyList<AnomalyDetectionResult>> DetectAnomaliesAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddDays(-30);
        var txs = await _transactions.ListByPeriodAsync(tenantId, start, end, ct);
        var outflows = txs.Where(t => t.Amount.Amount < 0).ToList();
        var avg = outflows.Select(t => Math.Abs(t.Amount.Amount)).DefaultIfEmpty(0).Average();
        return outflows
            .Where(t => avg > 0 && Math.Abs(t.Amount.Amount) > avg * 3)
            .Select(t =>
            {
                var amount = Math.Abs(t.Amount.Amount);
                var ratio = avg > 0 ? amount / (decimal)avg : 0m;
                return new AnomalyDetectionResult(
                    t.Id,
                    $"Débito {amount:0.00} EUR ({ratio:0.0}× a média de {avg:0.00} EUR).",
                    82m,
                    t.Description,
                    amount,
                    (decimal)avg);
            })
            .ToList();
    }

    public async Task<ExpenseAnalysisResult> AnalyzeExpensesAsync(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var txs = await _transactions.ListByPeriodAsync(tenantId, from, to, ct);
        var expenses = txs.Where(t => t.Amount.Amount < 0).ToList();
        var total = expenses.Sum(t => Math.Abs(t.Amount.Amount));
        var shares = await BuildTopCategoriesAsync(tenantId, expenses, ct);
        var facts = new ExpenseAnalysisFacts(from, to, total, shares);
        var factsJson = JsonSerializer.Serialize(facts, JsonOptions);
        var confidence = expenses.Count >= 5 ? 80m : expenses.Count >= 1 ? 65m : 50m;

        return new ExpenseAnalysisResult(
            "Análise de despesas",
            $"Despesas totais {total:0.00} EUR entre {from:yyyy-MM-dd} e {to:yyyy-MM-dd}.",
            shares,
            confidence,
            factsJson);
    }

    private async Task<IReadOnlyList<CategoryExpenseShare>> BuildTopCategoriesAsync(
        TenantId tenantId,
        IReadOnlyList<BankTransaction> expenses,
        CancellationToken ct)
    {
        var categories = await _categories.ListByTenantAsync(tenantId, ct);
        var names = categories.ToDictionary(c => c.Id.Value, c => c.Name);
        return expenses
            .GroupBy(t => t.CategoryId?.Value)
            .Select(g => new CategoryExpenseShare(
                g.Key.HasValue ? CategoryId.From(g.Key.Value) : null,
                g.Key.HasValue && names.TryGetValue(g.Key.Value, out var n) ? n : "Sem categoria",
                g.Sum(x => Math.Abs(x.Amount.Amount)),
                Currency.EUR))
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();
    }

    public async Task<CashFlowForecastResult> ForecastCashFlowAsync(TenantId tenantId, int horizonDays, CancellationToken ct = default)
    {
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
        var dailyNet = txs.Sum(t => t.Amount.Amount) / 30m;
        var projected = balance + dailyNet * horizonDays;
        var volatility = txs.Count == 0
            ? Math.Abs(dailyNet) * horizonDays * 0.2m
            : (decimal)Math.Sqrt((double)txs.Select(t => t.Amount.Amount).Average(a => (a - dailyNet) * (a - dailyNet)))
              * (decimal)Math.Sqrt(horizonDays);
        var confidence = Math.Clamp(75m - horizonDays * 0.15m, 40m, 85m);

        return new CashFlowForecastResult(
            horizonDays,
            projected,
            Currency.EUR,
            confidence,
            $"Forecast uses 30-day average daily net of {dailyNet:0.00} over {horizonDays} days.",
            projected - Math.Abs(volatility),
            projected + Math.Abs(volatility));
    }

    public async Task<IReadOnlyList<ActionRecommendation>> GenerateRecommendationsAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
        var dailyOut = txs.Where(t => t.Amount.Amount < 0).Sum(t => Math.Abs(t.Amount.Amount)) / 30m;
        var runway = dailyOut <= 0 ? 365 : (int)(balance / dailyOut);
        var list = new List<ActionRecommendation>();

        if (balance > 10_000m && dailyOut < balance * 0.02m)
            list.Add(new ActionRecommendation(
                "Deploy idle cash",
                $"You hold {balance:0.00} EUR with low burn — consider a remunerated account.",
                "Medium"));

        if (runway < 45)
            list.Add(new ActionRecommendation(
                "Extend runway",
                $"Estimated runway is {runway} days. Delay non-critical spend or accelerate receivables.",
                "High"));

        if (list.Count == 0)
            list.Add(new ActionRecommendation(
                "Keep monitoring",
                "Cash position looks stable for the next weeks.",
                "Low"));

        return list;
    }

    public async Task<InsolvencyRiskResult> AssessInsolvencyRiskAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
        var dailyOut = txs.Where(t => t.Amount.Amount < 0).Sum(t => Math.Abs(t.Amount.Amount)) / 30m;
        var forecast = await ForecastCashFlowAsync(tenantId, 30, ct);
        var runway = dailyOut <= 0 ? 365 : (int)(Math.Max(balance, 0) / dailyOut);

        var score = 10;
        var drivers = new List<string>();
        if (runway < 30) { score += 40; drivers.Add($"Short runway ({runway}d)"); }
        else if (runway < 60) { score += 20; drivers.Add($"Moderate runway ({runway}d)"); }

        if (forecast.ProjectedBalance < 0) { score += 30; drivers.Add("Negative 30d forecast"); }
        if (balance < dailyOut * 14) { score += 15; drivers.Add("Low cash buffer"); }

        score = Math.Clamp(score, 0, 100);
        var level = score switch
        {
            >= 70 => "High",
            >= 40 => "Medium",
            _ => "Low"
        };

        return new InsolvencyRiskResult(
            score,
            level,
            $"Treasury risk score {score}/100 ({level}).",
            drivers.Count == 0 ? ["Stable cash trend"] : drivers);
    }

    public async Task<PeriodComparisonResult> ComparePeriodsAsync(
        TenantId tenantId,
        bool yearOverYear,
        CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var currentStart = end.AddDays(-30);
        var previousStart = yearOverYear ? currentStart.AddYears(-1) : currentStart.AddDays(-30);
        var previousEnd = yearOverYear ? end.AddYears(-1) : currentStart.AddDays(-1);

        var current = await _transactions.ListByPeriodAsync(tenantId, currentStart, end, ct);
        var previous = await _transactions.ListByPeriodAsync(tenantId, previousStart, previousEnd, ct);
        var currency = current.FirstOrDefault()?.Amount.Currency
                       ?? previous.FirstOrDefault()?.Amount.Currency
                       ?? Currency.EUR;

        decimal Net(IReadOnlyList<Domain.Entities.BankTransaction> txs) =>
            txs.Where(t => t.Amount.Currency == currency).Sum(t => t.Amount.Amount);

        var curNet = Net(current);
        var prevNet = Net(previous);
        var change = prevNet == 0
            ? (curNet == 0 ? 0 : 100)
            : (curNet - prevNet) / Math.Abs(prevNet) * 100m;

        var label = yearOverYear ? "YoY" : "MoM";
        return new PeriodComparisonResult(
            $"{label} cash comparison",
            $"Net cash {curNet:0.00} vs previous {prevNet:0.00} ({change:+0.0;-0.0}%).",
            curNet,
            prevNet,
            change,
            currency,
            [
                $"Current period txs: {current.Count}",
                $"Previous period txs: {previous.Count}",
                change >= 0 ? "Net improved vs prior period." : "Net worsened vs prior period."
            ]);
    }

    public async Task<SeasonalityResult> DetectSeasonalityAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddMonths(-12);
        var txs = await _transactions.ListByPeriodAsync(tenantId, start, end, ct);
        var outflows = txs.Where(t => t.Amount.Amount < 0).ToList();
        var currency = outflows.FirstOrDefault()?.Amount.Currency ?? Currency.EUR;

        var monthly = outflows
            .Where(t => t.Amount.Currency == currency)
            .GroupBy(t => new { t.BookedAt.Year, t.BookedAt.Month })
            .Select(g =>
            {
                var total = g.Sum(x => Math.Abs(x.Amount.Amount));
                var days = DateTime.DaysInMonth(g.Key.Year, g.Key.Month);
                return new MonthlyOutflowAverage(g.Key.Year, g.Key.Month, total / days, total, currency);
            })
            .OrderBy(m => m.Year).ThenBy(m => m.Month)
            .ToList();

        if (monthly.Count == 0)
        {
            return new SeasonalityResult(
                "Seasonality (demo)",
                "No outflow data in the last 12 months.",
                [],
                []);
        }

        var avg = monthly.Average(m => m.TotalOutflow);
        var peaks = monthly
            .Where(m => m.TotalOutflow >= avg * 1.25m)
            .Select(m => m.Month)
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        var peakLabel = peaks.Count == 0
            ? "No clear peak months above 125% of monthly average."
            : $"Peak months (calendar): {string.Join(", ", peaks)}.";

        return new SeasonalityResult(
            "Seasonality analysis (demo)",
            $"Monthly average outflow {avg:0.00} {currency} over {monthly.Count} months. {peakLabel}",
            monthly,
            peaks);
    }

    public async Task<IReadOnlyList<RecurringPaymentDetection>> DetectRecurringPaymentsAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-90), end, ct);
        var outflows = txs.Where(t => t.Amount.Amount < 0).ToList();

        return outflows
            .GroupBy(t => NormalizeDescription(t.Description))
            .Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() >= 2)
            .Select(g =>
            {
                var ordered = g.OrderBy(t => t.BookedAt).ToList();
                var gaps = ordered
                    .Zip(ordered.Skip(1), (a, b) => (b.BookedAt - a.BookedAt).TotalDays)
                    .Where(d => d > 0)
                    .ToList();
                var avgGap = gaps.Count > 0 ? gaps.Average() : 30;
                var monthlyIsh = avgGap is >= 18 and <= 45 || (gaps.Count == 0 && ordered.Count >= 2);
                if (!monthlyIsh && avgGap is < 6 or > 60)
                    return null;

                var frequency = avgGap switch
                {
                    < 10 => "Weekly",
                    < 20 => "BiWeekly",
                    _ => "Monthly"
                };

                var pattern = ordered
                    .Select(t => t.Description.Trim())
                    .GroupBy(d => d, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(x => x.Count())
                    .First().Key;

                return new RecurringPaymentDetection(
                    pattern,
                    ordered.Average(t => Math.Abs(t.Amount.Amount)),
                    ordered.First().Amount.Currency,
                    frequency,
                    ordered.Count);
            })
            .Where(x => x is not null)
            .Cast<RecurringPaymentDetection>()
            .OrderByDescending(x => x.OccurrenceCount)
            .ToList();
    }

    public async Task<IReadOnlyList<NegotiationSuggestionResult>> SuggestNegotiationsAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddDays(-90);
        var suppliers = await _suppliers.ListByTenantAsync(tenantId, ct);
        var invoices = await _invoices.ListAsync(tenantId, status: null, dueBefore: null, ct);
        var txs = await _transactions.ListByPeriodAsync(tenantId, start, end, ct);
        var outflows = txs.Where(t => t.Amount.Amount < 0).ToList();

        var spendBySupplier = new Dictionary<Guid, (Supplier Supplier, decimal Spend, Currency Currency)>();

        foreach (var supplier in suppliers)
        {
            var invoiceSpend = invoices
                .Where(i => i.SupplierId == supplier.Id && i.DueDate >= start && i.DueDate <= end)
                .Sum(i => Math.Abs(i.Total.Amount));

            var nameNeedle = supplier.Name.Trim();
            var txSpend = string.IsNullOrWhiteSpace(nameNeedle)
                ? 0m
                : outflows
                    .Where(t => t.Description.Contains(nameNeedle, StringComparison.OrdinalIgnoreCase))
                    .Sum(t => Math.Abs(t.Amount.Amount));

            // Prefer invoice totals when present; otherwise use matching outbound txs.
            var spend = invoiceSpend > 0 ? invoiceSpend : txSpend;
            if (spend <= 0)
                continue;

            var currency = invoices.FirstOrDefault(i => i.SupplierId == supplier.Id)?.Total.Currency
                           ?? outflows.FirstOrDefault()?.Amount.Currency
                           ?? Currency.EUR;
            spendBySupplier[supplier.Id.Value] = (supplier, spend, currency);
        }

        // Also surface unnamed high outflows grouped by description when no suppliers matched.
        if (spendBySupplier.Count == 0 && outflows.Count > 0)
        {
            var topDesc = outflows
                .GroupBy(t => NormalizeDescription(t.Description))
                .Where(g => !string.IsNullOrWhiteSpace(g.Key))
                .Select(g => new
                {
                    Name = g.OrderByDescending(x => x.Description.Length).First().Description.Trim(),
                    Spend = g.Sum(x => Math.Abs(x.Amount.Amount)),
                    Currency = g.First().Amount.Currency
                })
                .OrderByDescending(x => x.Spend)
                .Take(3)
                .ToList();

            return topDesc.Select((d, idx) => BuildNegotiationSuggestion(
                null,
                d.Name,
                d.Spend,
                d.Currency,
                start,
                end,
                idx)).ToList();
        }

        return spendBySupplier.Values
            .OrderByDescending(x => x.Spend)
            .Take(3)
            .Select((x, idx) => BuildNegotiationSuggestion(
                x.Supplier.Id,
                x.Supplier.Name,
                x.Spend,
                x.Currency,
                start,
                end,
                idx))
            .ToList();
    }

    private static NegotiationSuggestionResult BuildNegotiationSuggestion(
        SupplierId? supplierId,
        string supplierName,
        decimal totalSpend,
        Currency currency,
        DateOnly periodStart,
        DateOnly periodEnd,
        int rankIndex)
    {
        var savingsPct = rankIndex switch
        {
            0 => 12m,
            1 => 8m,
            _ => 5m
        };

        var talkingPoints =
            $"Gastaste {totalSpend:0.00} {currency} com {supplierName} — há margem para renegociar. " +
            $"Peça desconto por volume, revise condições de pagamento e compare com alternativas no mercado. " +
            $"Meta indicativa: ~{savingsPct:0.#}% de poupança.";

        return new NegotiationSuggestionResult(
            supplierId,
            supplierName,
            totalSpend,
            currency,
            talkingPoints,
            savingsPct,
            periodStart,
            periodEnd);
    }

    private static string NormalizeDescription(string description)
    {
        var lower = description.Trim().ToLowerInvariant();
        lower = Regex.Replace(lower, @"\d+", " ");
        lower = Regex.Replace(lower, @"\s+", " ").Trim();
        return lower;
    }
}

public sealed class OllamaInsightGenerator : IAiInsightGenerator
{
    private readonly HttpClient _http;
    private readonly AiOptions _options;
    private readonly DemoAiInsightGenerator _fallback;
    private readonly ILogger<OllamaInsightGenerator> _logger;

    public OllamaInsightGenerator(
        HttpClient http,
        IOptions<AiOptions> options,
        DemoAiInsightGenerator fallback,
        ILogger<OllamaInsightGenerator> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds));
    }

    public async Task<FinancialBriefing> GenerateWeeklyBriefingAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var baseline = await _fallback.GenerateWeeklyBriefingAsync(tenantId, ct);
        if (string.IsNullOrWhiteSpace(baseline.FactsJson))
            return baseline;

        try
        {
            var prompt =
                "És um CFO assistant para PMEs portuguesas. Com base APENAS nestes factos JSON, escreve um briefing semanal em português. " +
                "NÃO inventes números. Responde JSON: {\"title\":\"...\",\"body\":\"...\"} onde body tem 2-4 parágrafos curtos e bullets.\n\n" +
                baseline.FactsJson;
            var text = await GenerateTextAsync(prompt, ct);
            var parsed = TryParseTitleBody(text);
            if (parsed is null)
                return baseline;

            var highlights = baseline.Highlights;
            return baseline with
            {
                Title = parsed.Value.Title,
                Summary = parsed.Value.Body,
                Highlights = highlights,
                Confidence = Math.Max(baseline.Confidence, 75m)
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama briefing failed; using heuristic fallback.");
            return baseline;
        }
    }

    public async Task<IReadOnlyList<AnomalyDetectionResult>> DetectAnomaliesAsync(TenantId tenantId, CancellationToken ct = default) =>
        await _fallback.DetectAnomaliesAsync(tenantId, ct);

    public async Task<ExpenseAnalysisResult> AnalyzeExpensesAsync(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var baseline = await _fallback.AnalyzeExpensesAsync(tenantId, from, to, ct);
        if (string.IsNullOrWhiteSpace(baseline.FactsJson))
            return baseline;

        try
        {
            var prompt =
                "És um analista financeiro. Com base APENAS nestes factos JSON de despesas, escreve um resumo em português com recomendações práticas. " +
                "NÃO inventes valores. Responde JSON: {\"title\":\"...\",\"body\":\"...\"}.\n\n" +
                baseline.FactsJson;
            var text = await GenerateTextAsync(prompt, ct);
            var parsed = TryParseTitleBody(text);
            if (parsed is null)
                return baseline;

            return baseline with
            {
                Title = parsed.Value.Title,
                Summary = parsed.Value.Body,
                Confidence = Math.Max(baseline.Confidence, 75m)
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama expense analysis failed; using heuristic fallback.");
            return baseline;
        }
    }

    public async Task<CashFlowForecastResult> ForecastCashFlowAsync(TenantId tenantId, int horizonDays, CancellationToken ct = default)
    {
        try
        {
            var text = await GenerateTextAsync($"Forecast cash flow {horizonDays} days for tenant {tenantId.Value}", ct);
            var baseline = await _fallback.ForecastCashFlowAsync(tenantId, horizonDays, ct);
            return baseline with { Narrative = text };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama forecast failed; using demo fallback.");
            return await _fallback.ForecastCashFlowAsync(tenantId, horizonDays, ct);
        }
    }

    public async Task<IReadOnlyList<RecurringPaymentDetection>> DetectRecurringPaymentsAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var baseline = await _fallback.DetectRecurringPaymentsAsync(tenantId, ct);
        if (baseline.Count == 0)
            return baseline;

        try
        {
            var summary = string.Join("; ", baseline.Select(b =>
                $"{b.DescriptionPattern} ~{b.AverageAmount:0.00} {b.Frequency}"));
            var narrative = await GenerateTextAsync(
                $"Summarize these recurring payments briefly: {summary}",
                ct);
            if (string.IsNullOrWhiteSpace(narrative))
                return baseline;

            // Keep structural detections; enrich first item pattern note via narrative is optional —
            // callers persist the list; narrative is reflected by regenerating display from demo data.
            _logger.LogDebug("Ollama recurring narrative: {Narrative}", narrative);
            return baseline;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama recurring narrative failed; using demo detections.");
            return baseline;
        }
    }

    public Task<IReadOnlyList<ActionRecommendation>> GenerateRecommendationsAsync(
        TenantId tenantId,
        CancellationToken ct = default) =>
        _fallback.GenerateRecommendationsAsync(tenantId, ct);

    public async Task<InsolvencyRiskResult> AssessInsolvencyRiskAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var baseline = await _fallback.AssessInsolvencyRiskAsync(tenantId, ct);
        try
        {
            var text = await GenerateTextAsync(
                $"Explain treasury risk score {baseline.Score} ({baseline.Level}): {baseline.Summary}",
                ct);
            return string.IsNullOrWhiteSpace(text)
                ? baseline
                : baseline with { Summary = text };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama insolvency narrative failed.");
            return baseline;
        }
    }

    public async Task<PeriodComparisonResult> ComparePeriodsAsync(
        TenantId tenantId,
        bool yearOverYear,
        CancellationToken ct = default)
    {
        var baseline = await _fallback.ComparePeriodsAsync(tenantId, yearOverYear, ct);
        try
        {
            var text = await GenerateTextAsync(
                $"Explain this cash comparison briefly: {baseline.Summary}",
                ct);
            return string.IsNullOrWhiteSpace(text)
                ? baseline
                : baseline with { Summary = text };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama period comparison failed.");
            return baseline;
        }
    }

    public async Task<SeasonalityResult> DetectSeasonalityAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var baseline = await _fallback.DetectSeasonalityAsync(tenantId, ct);
        try
        {
            var text = await GenerateTextAsync(
                $"Summarize this seasonality briefly: {baseline.Summary}",
                ct);
            return string.IsNullOrWhiteSpace(text)
                ? baseline
                : baseline with { Summary = text };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama seasonality narrative failed.");
            return baseline;
        }
    }

    public async Task<IReadOnlyList<NegotiationSuggestionResult>> SuggestNegotiationsAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var baseline = await _fallback.SuggestNegotiationsAsync(tenantId, ct);
        if (baseline.Count == 0)
            return baseline;

        try
        {
            var spendSummary = JsonSerializer.Serialize(baseline.Select(s => new
            {
                supplierId = s.SupplierId?.Value,
                supplierName = s.SupplierName,
                totalSpend = s.TotalSpend,
                currency = s.Currency.ToString(),
                periodStart = s.PeriodStart.ToString("yyyy-MM-dd"),
                periodEnd = s.PeriodEnd.ToString("yyyy-MM-dd")
            }));

            var prompt =
                "És um consultor financeiro para PME em Portugal. Dado o JSON de gastos por fornecedor " +
                "(últimos 90 dias), sugere pontos de renegociação. Responde APENAS com um JSON array, sem markdown, " +
                "no formato: [{\"supplierName\":\"...\",\"suggestedTalkingPoints\":\"...\",\"estimatedSavingsPercent\":10}]. " +
                "Os talking points devem ser em português e mencionar o valor gasto. Dados:\n" +
                spendSummary;

            var text = await GenerateTextAsync(prompt, ct);
            var parsed = TryParseNegotiationSuggestions(text, baseline);
            return parsed ?? baseline;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama negotiation suggestions failed; using demo fallback.");
            return baseline;
        }
    }

    private static IReadOnlyList<NegotiationSuggestionResult>? TryParseNegotiationSuggestions(
        string text,
        IReadOnlyList<NegotiationSuggestionResult> baseline)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var json = ExtractJsonArray(text);
        if (json is null)
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return null;

            var results = new List<NegotiationSuggestionResult>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var name = el.TryGetProperty("supplierName", out var n) ? n.GetString() : null;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                var talking = el.TryGetProperty("suggestedTalkingPoints", out var t)
                    ? t.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(talking))
                    talking = el.TryGetProperty("summary", out var s) ? s.GetString() : null;
                if (string.IsNullOrWhiteSpace(talking))
                    continue;

                decimal? savings = null;
                if (el.TryGetProperty("estimatedSavingsPercent", out var p) &&
                    p.ValueKind is JsonValueKind.Number)
                    savings = p.GetDecimal();

                var match = baseline.FirstOrDefault(b =>
                    string.Equals(b.SupplierName, name, StringComparison.OrdinalIgnoreCase));

                results.Add(new NegotiationSuggestionResult(
                    match?.SupplierId,
                    name.Trim(),
                    match?.TotalSpend ?? 0m,
                    match?.Currency ?? Currency.EUR,
                    talking.Trim(),
                    savings ?? match?.EstimatedSavingsPercent,
                    match?.PeriodStart ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-90),
                    match?.PeriodEnd ?? DateOnly.FromDateTime(DateTime.UtcNow)));
            }

            return results.Count > 0 ? results : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ExtractJsonArray(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var lines = trimmed.Split('\n');
            trimmed = string.Join('\n', lines.Skip(1).TakeWhile(l => !l.TrimStart().StartsWith("```", StringComparison.Ordinal)));
        }

        var start = trimmed.IndexOf('[');
        var end = trimmed.LastIndexOf(']');
        if (start < 0 || end <= start)
            return null;

        return trimmed[start..(end + 1)];
    }

    private static (string Title, string Body)? TryParseTitleBody(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var json = ExtractJsonObject(text) ?? ExtractJsonArray(text);
        // Prefer object
        json = ExtractJsonObject(text);
        if (json is null)
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var title = root.TryGetProperty("title", out var t) ? t.GetString() : null;
            var body = root.TryGetProperty("body", out var b) ? b.GetString() : null;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
                return null;
            return (title.Trim(), body.Trim());
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ExtractJsonObject(string text)
    {
        var trimmed = text.Trim();
        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;
        return trimmed[start..(end + 1)];
    }

    private async Task<string> GenerateTextAsync(string prompt, CancellationToken ct)
    {
        var payload = new
        {
            model = _options.Model,
            prompt,
            stream = false
        };

        using var response = await _http.PostAsJsonAsync("api/generate", payload, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.TryGetProperty("response", out var r)
            ? r.GetString() ?? string.Empty
            : string.Empty;
    }
}

public sealed class DemoCategorizer : ICategorizer
{
    private static readonly (string Needle, string Category)[] Rules =
    [
        ("continente", "Groceries"),
        ("pingo doce", "Groceries"),
        ("edp", "Utilities"),
        ("nos ", "Telecom"),
        ("vodafone", "Telecom"),
        ("uber", "Transport"),
        ("bolt", "Transport"),
        ("salary", "Income"),
        ("pagamento", "Income")
    ];

    private readonly ICategorizationRuleRepository _rules;
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;

    public DemoCategorizer(
        ICategorizationRuleRepository rules,
        ICategoryRepository categories,
        ITenantContext tenantContext)
    {
        _rules = rules;
        _categories = categories;
        _tenantContext = tenantContext;
    }

    public async Task<CategorySuggestion> CategorizeAsync(
        string description,
        decimal amount,
        Currency currency,
        CancellationToken ct = default)
    {
        if (_tenantContext.HasTenant)
        {
            var enabled = (await _rules.ListEnabledAsync(_tenantContext.TenantId, ct))
                .OrderByDescending(r => r.Priority)
                .ToList();

            var match = enabled.FirstOrDefault(r => r.Matches(description));
            if (match is not null)
            {
                var category = await _categories.GetByIdAsync(match.CategoryId, _tenantContext.TenantId, ct);
                if (category is not null)
                    return new CategorySuggestion(category.Id, category.Name, 0.99m);
            }
        }

        var lower = description.ToLowerInvariant();
        foreach (var (needle, category) in Rules)
        {
            if (lower.Contains(needle, StringComparison.Ordinal))
                return new CategorySuggestion(null, category, 0.9m);
        }

        return new CategorySuggestion(null, amount < 0 ? "Expenses" : "Income", 0.4m);
    }
}

public sealed class OllamaCategorizer : ICategorizer
{
    private readonly HttpClient _http;
    private readonly AiOptions _options;
    private readonly DemoCategorizer _fallback;
    private readonly ILogger<OllamaCategorizer> _logger;

    public OllamaCategorizer(
        HttpClient http,
        IOptions<AiOptions> options,
        DemoCategorizer fallback,
        ILogger<OllamaCategorizer> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds));
    }

    public async Task<CategorySuggestion> CategorizeAsync(
        string description,
        decimal amount,
        Currency currency,
        CancellationToken ct = default)
    {
        try
        {
            var prompt =
                $"Classify this bank transaction into a short category name (one or two words). " +
                $"Description: \"{description}\". Amount: {amount} {currency}. " +
                "Reply with only the category name.";
            var text = await GenerateTextAsync(prompt, ct);
            var name = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 64)
                return await _fallback.CategorizeAsync(description, amount, currency, ct);

            return new CategorySuggestion(null, name.Trim('"', ' ', '.'), 0.7m);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama categorize failed; using demo fallback.");
            return await _fallback.CategorizeAsync(description, amount, currency, ct);
        }
    }

    private async Task<string> GenerateTextAsync(string prompt, CancellationToken ct)
    {
        var payload = new
        {
            model = _options.Model,
            prompt,
            stream = false
        };

        using var response = await _http.PostAsJsonAsync("api/generate", payload, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.TryGetProperty("response", out var r)
            ? r.GetString() ?? string.Empty
            : string.Empty;
    }
}
