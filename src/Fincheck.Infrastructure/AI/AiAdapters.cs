using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.AI;

public sealed class DemoAiInsightGenerator : IAiInsightGenerator
{
    private readonly IBankTransactionRepository _transactions;
    private readonly IBankAccountRepository _accounts;

    public DemoAiInsightGenerator(IBankTransactionRepository transactions, IBankAccountRepository accounts)
    {
        _transactions = transactions;
        _accounts = accounts;
    }

    public async Task<FinancialBriefing> GenerateWeeklyBriefingAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddDays(-7);
        var txs = await _transactions.ListByPeriodAsync(tenantId, start, end, ct);
        var expenses = txs.Where(t => t.Amount.Amount < 0).Sum(t => Math.Abs(t.Amount.Amount));
        var income = txs.Where(t => t.Amount.Amount > 0).Sum(t => t.Amount.Amount);

        return new FinancialBriefing(
            "Weekly financial briefing (demo)",
            $"In the last 7 days you had {income:0.00} income and {expenses:0.00} expenses across {txs.Count} transactions.",
            start,
            end,
            [
                $"Net cash movement: {(income - expenses):0.00}",
                txs.Count == 0 ? "No transactions in period." : $"Largest outflow count: {txs.Count(t => t.Amount.Amount < 0)}"
            ]);
    }

    public async Task<IReadOnlyList<AnomalyDetectionResult>> DetectAnomaliesAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
        var avg = txs.Where(t => t.Amount.Amount < 0).Select(t => Math.Abs(t.Amount.Amount)).DefaultIfEmpty(0).Average();
        return txs
            .Where(t => t.Amount.Amount < 0 && Math.Abs(t.Amount.Amount) > avg * 3 && avg > 0)
            .Select(t => new AnomalyDetectionResult(t.Id, "Amount significantly above recent average.", 0.82m))
            .ToList();
    }

    public async Task<ExpenseAnalysisResult> AnalyzeExpensesAsync(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var txs = await _transactions.ListByPeriodAsync(tenantId, from, to, ct);
        var expenses = txs.Where(t => t.Amount.Amount < 0).ToList();
        var total = expenses.Sum(t => Math.Abs(t.Amount.Amount));
        var shares = expenses
            .GroupBy(t => t.CategoryId?.Value)
            .Select(g => new CategoryExpenseShare(
                g.Key.HasValue ? CategoryId.From(g.Key.Value) : null,
                g.Key.HasValue ? "Category" : "Uncategorized",
                g.Sum(x => Math.Abs(x.Amount.Amount)),
                Currency.EUR))
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();

        return new ExpenseAnalysisResult(
            "Expense analysis (demo)",
            $"Total expenses {total:0.00} EUR between {from} and {to}.",
            shares);
    }

    public async Task<CashFlowForecastResult> ForecastCashFlowAsync(TenantId tenantId, int horizonDays, CancellationToken ct = default)
    {
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
        var dailyNet = txs.Sum(t => t.Amount.Amount) / 30m;
        var projected = balance + dailyNet * horizonDays;

        return new CashFlowForecastResult(
            horizonDays,
            projected,
            Currency.EUR,
            0.75m,
            $"Demo forecast assumes recent 30-day average daily net of {dailyNet:0.00}.");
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
        try
        {
            var prompt = $"Generate a short weekly financial briefing for tenant {tenantId.Value}.";
            var text = await GenerateTextAsync(prompt, ct);
            var end = DateOnly.FromDateTime(DateTime.UtcNow);
            return new FinancialBriefing("Weekly briefing", text, end.AddDays(-7), end, [text]);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama briefing failed; using demo fallback.");
            return await _fallback.GenerateWeeklyBriefingAsync(tenantId, ct);
        }
    }

    public Task<IReadOnlyList<AnomalyDetectionResult>> DetectAnomaliesAsync(TenantId tenantId, CancellationToken ct = default) =>
        _fallback.DetectAnomaliesAsync(tenantId, ct);

    public Task<ExpenseAnalysisResult> AnalyzeExpensesAsync(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        _fallback.AnalyzeExpensesAsync(tenantId, from, to, ct);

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

    public Task<CategorySuggestion> CategorizeAsync(string description, decimal amount, Currency currency, CancellationToken ct = default)
    {
        var lower = description.ToLowerInvariant();
        foreach (var (needle, category) in Rules)
        {
            if (lower.Contains(needle, StringComparison.Ordinal))
                return Task.FromResult(new CategorySuggestion(null, category, 0.9m));
        }

        return Task.FromResult(new CategorySuggestion(null, amount < 0 ? "Expenses" : "Income", 0.4m));
    }
}
