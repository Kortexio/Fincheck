using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Banking;

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record ImportBankTransactionsCsvCommand(Guid? AccountId, string CsvContent)
    : IRequest<Result<int>>;

public sealed class ImportBankTransactionsCsvCommandHandler
    : IRequestHandler<ImportBankTransactionsCsvCommand, Result<int>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ImportBankTransactionsCsvCommandHandler(
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _accounts = accounts;
        _transactions = transactions;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(ImportBankTransactionsCsvCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.CsvContent))
            return Result.Failure<int>(Error.Validation("Banking.CsvEmpty", "CSV content is empty."));

        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        if (accounts.Count == 0)
            return Result.Failure<int>(ApplicationErrors.BankAccount.NotFound);

        BankAccount? account = null;
        if (request.AccountId is Guid id)
            account = accounts.FirstOrDefault(a => a.Id.Value == id);
        account ??= accounts[0];

        if (account is null)
            return Result.Failure<int>(ApplicationErrors.BankAccount.NotFound);

        var rows = BankCsvParser.Parse(request.CsvContent);
        if (rows.Count == 0)
            return Result.Failure<int>(Error.Validation("Banking.CsvNoRows", "No valid CSV rows found (Date,Description,Amount)."));

        var created = new List<BankTransaction>();
        foreach (var row in rows)
        {
            var money = Money.FromSigned(row.Amount, account.Currency);
            var bookedAt = row.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            created.Add(BankTransaction.Create(
                _tenantContext.TenantId,
                account.Id,
                money,
                row.Description,
                new DateTimeOffset(bookedAt, TimeSpan.Zero)));
        }

        await _transactions.AddRangeAsync(created, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(created.Count);
    }
}

internal static class BankCsvParser
{
    public static IReadOnlyList<(DateOnly Date, string Description, decimal Amount)> Parse(string csv)
    {
        var lines = csv
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (lines.Length == 0)
            return [];

        var start = 0;
        int dateIdx = 0, descIdx = 1, amountIdx = 2;
        var headerParts = SplitCsvLine(lines[0]);
        if (LooksLikeHeader(headerParts))
        {
            dateIdx = IndexOf(headerParts, "date", "data", "booked", "booking");
            descIdx = IndexOf(headerParts, "description", "desc", "memo", "narration", "details", "descricao", "descrição");
            amountIdx = IndexOf(headerParts, "amount", "value", "valor", "montante");
            if (dateIdx < 0) dateIdx = 0;
            if (descIdx < 0) descIdx = Math.Min(1, headerParts.Length - 1);
            if (amountIdx < 0) amountIdx = Math.Min(2, headerParts.Length - 1);
            start = 1;
        }

        var results = new List<(DateOnly, string, decimal)>();
        for (var i = start; i < lines.Length; i++)
        {
            var cols = SplitCsvLine(lines[i]);
            if (cols.Length == 0)
                continue;

            var dateRaw = SafeGet(cols, dateIdx);
            var desc = SafeGet(cols, descIdx);
            var amountRaw = SafeGet(cols, amountIdx);

            if (!TryParseDate(dateRaw, out var date))
                continue;
            if (!TryParseAmount(amountRaw, out var amount))
                continue;
            if (string.IsNullOrWhiteSpace(desc))
                desc = "(imported)";

            results.Add((date, desc.Trim(), amount));
        }

        return results;
    }

    private static bool LooksLikeHeader(string[] parts) =>
        parts.Any(p =>
        {
            var n = Normalize(p);
            return n is "date" or "data" or "description" or "desc" or "amount" or "valor" or "value";
        });

    private static int IndexOf(string[] parts, params string[] names)
    {
        for (var i = 0; i < parts.Length; i++)
        {
            var n = Normalize(parts[i]);
            if (names.Any(x => n == Normalize(x) || n.Contains(Normalize(x), StringComparison.Ordinal)))
                return i;
        }
        return -1;
    }

    private static string Normalize(string value) =>
        value.Trim().Trim('"').ToLowerInvariant();

    private static string[] SplitCsvLine(string line)
    {
        var list = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;
        foreach (var ch in line)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (ch == ',' && !inQuotes)
            {
                list.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        list.Add(current.ToString().Trim());
        return list.ToArray();
    }

    private static string SafeGet(string[] cols, int idx) =>
        idx >= 0 && idx < cols.Length ? cols[idx].Trim().Trim('"') : string.Empty;

    private static bool TryParseDate(string raw, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string[] formats =
        [
            "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy",
            "MM/dd/yyyy", "yyyy/MM/dd", "dd.MM.yyyy"
        ];

        if (DateOnly.TryParseExact(raw, formats, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out date))
            return true;

        return DateOnly.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out date)
               || DateOnly.TryParse(raw, new System.Globalization.CultureInfo("pt-PT"), out date);
    }

    private static bool TryParseAmount(string raw, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var cleaned = raw.Trim().Trim('"').Replace(" ", "", StringComparison.Ordinal);
        if (cleaned.Contains(',') && cleaned.Contains('.'))
        {
            // 1.234,56 → European
            cleaned = cleaned.Replace(".", "", StringComparison.Ordinal).Replace(',', '.');
        }
        else if (cleaned.Contains(',') && !cleaned.Contains('.'))
        {
            cleaned = cleaned.Replace(',', '.');
        }

        return decimal.TryParse(cleaned, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out amount);
    }
}
