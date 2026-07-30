using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Models;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.AI;

public sealed class DemoFinancialChat : IFinancialChat
{
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IInvoiceRepository _invoices;

    public DemoFinancialChat(
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IInvoiceRepository invoices)
    {
        _accounts = accounts;
        _transactions = transactions;
        _invoices = invoices;
    }

    public async Task<FinancialChatReply> AskAsync(
        TenantId tenantId,
        string question,
        string? sessionId = null,
        string? userId = null,
        CancellationToken ct = default)
    {
        var q = question.ToLowerInvariant();
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var effectiveSession = string.IsNullOrWhiteSpace(sessionId)
            ? Guid.NewGuid().ToString("N")
            : sessionId.Trim();

        string answer;
        if (ContainsAny(q, "saldo", "balance", "caixa", "cash"))
        {
            var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
            if (accounts.Count == 0)
                answer = "Não há contas bancárias ligadas.";
            else
            {
                var lines = accounts.Select(a =>
                    $"• {a.BankName}: {a.Balance.Amount:0.00} {a.Currency}");
                var totalByCurrency = accounts
                    .GroupBy(a => a.Currency)
                    .Select(g => $"{g.Sum(x => x.Balance.Amount):0.00} {g.Key}");
                answer = "Saldos atuais:\n" + string.Join("\n", lines)
                       + "\n\nTotais: " + string.Join(", ", totalByCurrency);
            }
        }
        else if (ContainsAny(q, "despesa", "expense", "gasto", "outflow", "saída", "saida"))
        {
            var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
            var outflows = txs.Where(t => t.Amount.Amount < 0).ToList();
            var total = outflows.Sum(t => Math.Abs(t.Amount.Amount));
            var top = outflows
                .OrderBy(t => t.Amount.Amount)
                .Take(5)
                .Select(t => $"• {t.BookedAt:d} {t.Description}: {t.Amount.Amount:0.00} {t.Amount.Currency}");
            answer = $"Despesas nos últimos 30 dias: {total:0.00} ({outflows.Count} movimentos).\n"
                   + string.Join("\n", top);
        }
        else if (ContainsAny(q, "fatura", "invoice", "conta a pagar", "payable"))
        {
            var pending = await _invoices.GetPendingReviewAsync(tenantId, ct);
            var approved = await _invoices.ListAsync(tenantId, InvoiceStatus.Approved, end.AddDays(30), ct);
            answer = $"Faturas em revisão: {pending.Count}.\n"
                   + $"Aprovadas com vencimento até {end.AddDays(30):d}: {approved.Count} "
                   + $"(total {approved.Sum(i => i.Total.Amount):0.00}).";
        }
        else
        {
            answer = "Posso ajudar com perguntas sobre saldo/balance, despesas/expenses ou faturas/invoices. "
                   + "Reformule a pergunta com uma dessas palavras-chave.";
        }

        return new FinancialChatReply { Answer = answer, SessionId = effectiveSession };
    }

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(n => haystack.Contains(n, StringComparison.Ordinal));
}

public sealed class OllamaFinancialChat : IFinancialChat
{
    private readonly HttpClient _http;
    private readonly AiOptions _options;
    private readonly DemoFinancialChat _fallback;
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly IInvoiceRepository _invoices;
    private readonly ILogger<OllamaFinancialChat> _logger;

    public OllamaFinancialChat(
        HttpClient http,
        IOptions<AiOptions> options,
        DemoFinancialChat fallback,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IInvoiceRepository invoices,
        ILogger<OllamaFinancialChat> logger)
    {
        _http = http;
        _options = options.Value;
        _fallback = fallback;
        _accounts = accounts;
        _transactions = transactions;
        _invoices = invoices;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds));
    }

    public async Task<FinancialChatReply> AskAsync(
        TenantId tenantId,
        string question,
        string? sessionId = null,
        string? userId = null,
        CancellationToken ct = default)
    {
        var effectiveSession = string.IsNullOrWhiteSpace(sessionId)
            ? Guid.NewGuid().ToString("N")
            : sessionId.Trim();

        try
        {
            var context = await BuildContextAsync(tenantId, ct);
            var prompt = new StringBuilder()
                .AppendLine("You are Fincheck, a concise financial assistant for a Portuguese SME.")
                .AppendLine("Use only the context below. Answer in Portuguese. If unsure, say so.")
                .AppendLine("Context:")
                .AppendLine(context)
                .AppendLine("Question: " + question)
                .Append("Answer:")
                .ToString();

            var text = await GenerateTextAsync(prompt, ct);
            if (string.IsNullOrWhiteSpace(text))
                return await _fallback.AskAsync(tenantId, question, effectiveSession, userId, ct);

            return new FinancialChatReply { Answer = text.Trim(), SessionId = effectiveSession };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama financial chat failed; using demo router.");
            return await _fallback.AskAsync(tenantId, question, effectiveSession, userId, ct);
        }
    }

    private async Task<string> BuildContextAsync(TenantId tenantId, CancellationToken ct)
    {
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var txs = await _transactions.ListByPeriodAsync(tenantId, end.AddDays(-30), end, ct);
        var pending = await _invoices.GetPendingReviewAsync(tenantId, ct);
        var sb = new StringBuilder();
        sb.AppendLine("Accounts: " + string.Join("; ",
            accounts.Select(a => $"{a.BankName} {a.Balance.Amount:0.00} {a.Currency}")));
        sb.AppendLine($"30d net: {txs.Sum(t => t.Amount.Amount):0.00} across {txs.Count} txs");
        sb.AppendLine($"Pending invoices: {pending.Count}");
        return sb.ToString();
    }

    private async Task<string> GenerateTextAsync(string prompt, CancellationToken ct)
    {
        var payload = new { model = _options.Model, prompt, stream = false };
        using var response = await _http.PostAsJsonAsync("api/generate", payload, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.TryGetProperty("response", out var r)
            ? r.GetString() ?? string.Empty
            : string.Empty;
    }
}
