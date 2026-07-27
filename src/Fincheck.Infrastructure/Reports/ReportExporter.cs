using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.ValueObjects;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Fincheck.Infrastructure.Reports;

public sealed class ReportExporter : IReportExporter
{
    private static readonly string[] FixedCostCategoryHints =
    [
        "rent", "renda", "utilities", "telecom", "insurance", "seguro", "subscription", "salário", "salary", "fixed"
    ];

    private readonly IBankTransactionRepository _transactions;
    private readonly IBankAccountRepository _accounts;
    private readonly ICategoryRepository _categories;
    private readonly ICashFlowForecastRepository _forecasts;
    private readonly IInvoiceRepository _invoices;

    static ReportExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReportExporter(
        IBankTransactionRepository transactions,
        IBankAccountRepository accounts,
        ICategoryRepository categories,
        ICashFlowForecastRepository forecasts,
        IInvoiceRepository invoices)
    {
        _transactions = transactions;
        _accounts = accounts;
        _categories = categories;
        _forecasts = forecasts;
        _invoices = invoices;
    }

    public async Task<ReportFile> ExportTransactionsCsvAsync(
        TenantId tenantId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        var fromDate = from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(-1));
        var toDate = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var txs = await _transactions.ListByPeriodAsync(tenantId, fromDate, toDate, ct);

        var sb = new StringBuilder();
        sb.AppendLine("BookedAt,Description,Amount,Currency,CategoryId,IsCategorized");
        foreach (var tx in txs)
        {
            sb.Append(tx.BookedAt.UtcDateTime.ToString("o", CultureInfo.InvariantCulture)).Append(',')
                .Append('"').Append(tx.Description.Replace("\"", "\"\"")).Append('"').Append(',')
                .Append(tx.Amount.Amount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(tx.Amount.Currency).Append(',')
                .Append(tx.CategoryId?.Value.ToString() ?? "").Append(',')
                .Append(tx.IsCategorized)
                .AppendLine();
        }

        return new ReportFile(
            $"transactions_{fromDate:yyyyMMdd}_{toDate:yyyyMMdd}.csv",
            "text/csv",
            Encoding.UTF8.GetBytes(sb.ToString()));
    }

    public async Task<ReportFile> ExportCashFlowPdfAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default)
    {
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var forecast = await _forecasts.GetLatestAsync(tenantId, ct);
        var txs = await _transactions.ListByPeriodAsync(tenantId, periodStart, periodEnd, ct);
        var income = txs.Where(t => t.Amount.Amount > 0).Sum(t => t.Amount.Amount);
        var expenses = txs.Where(t => t.Amount.Amount < 0).Sum(t => Math.Abs(t.Amount.Amount));

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Margin(40);
                page.Header().Text("Fincheck — Cash Flow Report").SemiBold().FontSize(18);
                page.Content().Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Text($"Period: {periodStart} → {periodEnd}");
                    col.Item().Text($"Current balance: {balance:0.00}");
                    col.Item().Text($"Income: {income:0.00}");
                    col.Item().Text($"Expenses: {expenses:0.00}");
                    col.Item().Text($"Net: {(income - expenses):0.00}");
                    if (forecast is not null)
                        col.Item().Text($"Latest forecast ({forecast.HorizonDays}d): {forecast.ProjectedBalance}");
                });
                page.Footer().AlignCenter().Text(txt =>
                {
                    txt.Span("Generated ");
                    txt.Span(DateTime.UtcNow.ToString("u"));
                });
            });
        }).GeneratePdf();

        return new ReportFile(
            $"cashflow_{periodStart:yyyyMMdd}_{periodEnd:yyyyMMdd}.pdf",
            "application/pdf",
            bytes);
    }

    public async Task<ReportFile> ExportCategoryStatementAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default)
    {
        var txs = await _transactions.ListByPeriodAsync(tenantId, periodStart, periodEnd, ct);
        var categories = await _categories.ListByTenantAsync(tenantId, ct);
        var catNames = categories.ToDictionary(c => c.Id.Value, c => c.Name);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Categories");
        sheet.Cell(1, 1).Value = "Category";
        sheet.Cell(1, 2).Value = "Amount";
        sheet.Cell(1, 3).Value = "Currency";

        var groups = txs
            .Where(t => t.Amount.Amount < 0)
            .GroupBy(t => t.CategoryId?.Value)
            .Select(g => new
            {
                Name = g.Key.HasValue && catNames.TryGetValue(g.Key.Value, out var n) ? n : "Uncategorized",
                Amount = g.Sum(x => Math.Abs(x.Amount.Amount)),
                Currency = g.First().Amount.Currency.ToString()
            })
            .OrderByDescending(x => x.Amount)
            .ToList();

        for (var i = 0; i < groups.Count; i++)
        {
            sheet.Cell(i + 2, 1).Value = groups[i].Name;
            sheet.Cell(i + 2, 2).Value = groups[i].Amount;
            sheet.Cell(i + 2, 3).Value = groups[i].Currency;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(
            $"categories_{periodStart:yyyyMMdd}_{periodEnd:yyyyMMdd}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            stream.ToArray());
    }

    public async Task<ReportFile> ExportFixedCostsAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default)
    {
        var txs = await _transactions.ListByPeriodAsync(tenantId, periodStart, periodEnd, ct);
        var categories = await _categories.ListByTenantAsync(tenantId, ct);
        var catNames = categories.ToDictionary(c => c.Id.Value, c => c.Name);

        var outflows = txs.Where(t => t.Amount.Amount < 0).ToList();

        // Recurring detection by normalized description (appear 2+ times).
        var recurring = outflows
            .GroupBy(t => NormalizeDescription(t.Description))
            .Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() >= 2)
            .Select(g => new
            {
                Pattern = g.Key,
                Average = g.Average(t => Math.Abs(t.Amount.Amount)),
                Count = g.Count(),
                Source = "Recurring"
            })
            .ToList();

        // Also include categorized fixed-cost-like expenses (once).
        var byCategory = outflows
            .Where(t => t.CategoryId is not null
                        && catNames.TryGetValue(t.CategoryId.Value.Value, out var name)
                        && FixedCostCategoryHints.Any(h => name.Contains(h, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(t => catNames[t.CategoryId!.Value.Value])
            .Select(g => new
            {
                Pattern = g.Key,
                Average = g.Average(t => Math.Abs(t.Amount.Amount)),
                Count = g.Count(),
                Source = "Category"
            })
            .ToList();

        var rows = recurring
            .Concat(byCategory)
            .GroupBy(x => x.Pattern, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Count).First())
            .OrderByDescending(x => x.Average)
            .ToList();

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("FixedCosts");
        sheet.Cell(1, 1).Value = "Pattern";
        sheet.Cell(1, 2).Value = "AverageAmount";
        sheet.Cell(1, 3).Value = "Occurrences";
        sheet.Cell(1, 4).Value = "Source";

        for (var i = 0; i < rows.Count; i++)
        {
            sheet.Cell(i + 2, 1).Value = rows[i].Pattern;
            sheet.Cell(i + 2, 2).Value = rows[i].Average;
            sheet.Cell(i + 2, 3).Value = rows[i].Count;
            sheet.Cell(i + 2, 4).Value = rows[i].Source;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(
            $"fixed_costs_{periodStart:yyyyMMdd}_{periodEnd:yyyyMMdd}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            stream.ToArray());
    }

    public async Task<ReportFile> ExportAccountantTocCsvAsync(
        TenantId tenantId,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken ct = default)
    {
        var txs = await _transactions.ListByPeriodAsync(tenantId, periodStart, periodEnd, ct);
        var categories = await _categories.ListByTenantAsync(tenantId, ct);
        var catNames = categories.ToDictionary(c => c.Id.Value, c => c.Name);

        var sb = new StringBuilder();
        sb.AppendLine("Date,Description,Category,Amount,IVA23");
        foreach (var tx in txs)
        {
            var category = tx.CategoryId is not null && catNames.TryGetValue(tx.CategoryId.Value.Value, out var n)
                ? n
                : "Uncategorized";
            var amount = tx.Amount.Amount;
            // Stub: assume amounts are VAT-inclusive at 23%.
            var iva = Math.Round(Math.Abs(amount) * 0.23m / 1.23m, 2, MidpointRounding.AwayFromZero);

            sb.Append(DateOnly.FromDateTime(tx.BookedAt.UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',')
                .Append('"').Append(tx.Description.Replace("\"", "\"\"")).Append('"').Append(',')
                .Append('"').Append(category.Replace("\"", "\"\"")).Append('"').Append(',')
                .Append(amount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(iva.ToString(CultureInfo.InvariantCulture))
                .AppendLine();
        }

        return new ReportFile(
            $"toc_{periodStart:yyyyMMdd}_{periodEnd:yyyyMMdd}.csv",
            "text/csv",
            Encoding.UTF8.GetBytes(sb.ToString()));
    }

    public async Task<ReportFile> ExportForecastAsync(
        TenantId tenantId,
        string format,
        int horizonMonths = 3,
        CancellationToken ct = default)
    {
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var balance = accounts.Sum(a => a.Balance.Amount);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var historyStart = today.AddMonths(-3);
        var txs = await _transactions.ListByPeriodAsync(tenantId, historyStart, today, ct);
        var monthlyNet = txs.Sum(t => t.Amount.Amount) / 3m;
        var stored = await _forecasts.GetLatestAsync(tenantId, ct);

        var months = Enumerable.Range(1, Math.Clamp(horizonMonths, 1, 12))
            .Select(i =>
            {
                var month = today.AddMonths(i);
                var projected = balance + monthlyNet * i;
                return new
                {
                    Month = month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    ProjectedBalance = projected,
                    AssumedNet = monthlyNet
                };
            })
            .ToList();

        if (string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase)
            || string.Equals(format, "excel", StringComparison.OrdinalIgnoreCase))
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Forecast");
            sheet.Cell(1, 1).Value = "Month";
            sheet.Cell(1, 2).Value = "ProjectedBalance";
            sheet.Cell(1, 3).Value = "AssumedMonthlyNet";
            sheet.Cell(1, 4).Value = "StartingBalance";
            if (stored is not null)
                sheet.Cell(1, 5).Value = "StoredForecast";

            for (var i = 0; i < months.Count; i++)
            {
                sheet.Cell(i + 2, 1).Value = months[i].Month;
                sheet.Cell(i + 2, 2).Value = months[i].ProjectedBalance;
                sheet.Cell(i + 2, 3).Value = months[i].AssumedNet;
                sheet.Cell(i + 2, 4).Value = balance;
                if (stored is not null)
                    sheet.Cell(i + 2, 5).Value = stored.ProjectedBalance.Amount;
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return new ReportFile(
                $"forecast_{horizonMonths}m.xlsx",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                stream.ToArray());
        }

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Margin(40);
                page.Header().Text($"Fincheck — {horizonMonths}-Month Forecast").SemiBold().FontSize(18);
                page.Content().Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Text($"Starting balance: {balance:0.00}");
                    col.Item().Text($"Assumed monthly net (last 3 months avg): {monthlyNet:0.00}");
                    if (stored is not null)
                        col.Item().Text($"Latest stored forecast ({stored.HorizonDays}d): {stored.ProjectedBalance}");
                    col.Item().Text("Projections:").SemiBold();
                    foreach (var m in months)
                        col.Item().Text($"{m.Month}: {m.ProjectedBalance:0.00}");
                });
                page.Footer().AlignCenter().Text($"Generated {DateTime.UtcNow:u}");
            });
        }).GeneratePdf();

        return new ReportFile(
            $"forecast_{horizonMonths}m.pdf",
            "application/pdf",
            bytes);
    }

    public async Task<ReportFile> ExportExecutiveDashboardPdfAsync(
        TenantId tenantId,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var accounts = await _accounts.ListByTenantAsync(tenantId, ct);
        var currency = accounts.FirstOrDefault()?.Currency.ToString() ?? "EUR";
        var currencyEnum = accounts.FirstOrDefault()?.Currency ?? Domain.Enums.Currency.EUR;
        var totalBalance = accounts.Where(a => a.Currency == currencyEnum).Sum(a => a.Balance.Amount);

        var from30 = today.AddDays(-30);
        var from90 = today.AddDays(-90);
        var recent90 = await _transactions.ListByPeriodAsync(tenantId, from90, today, ct);
        var recent30 = recent90
            .Where(t => DateOnly.FromDateTime(t.BookedAt.UtcDateTime) >= from30)
            .ToList();

        var outflows90 = recent90
            .Where(t => t.Amount.Currency == currencyEnum && t.Amount.Amount < 0)
            .Sum(t => Math.Abs(t.Amount.Amount));
        var dailyOutflow = outflows90 / 90m;
        var monthlyBurn = dailyOutflow * 30m;
        var runwayDays = dailyOutflow <= 0
            ? 365
            : (int)Math.Floor(Math.Max(totalBalance, 0) / dailyOutflow);

        var inflows30 = recent30
            .Where(t => t.Amount.Currency == currencyEnum && t.Amount.Amount > 0)
            .Sum(t => t.Amount.Amount);
        var outflows30 = recent30
            .Where(t => t.Amount.Currency == currencyEnum && t.Amount.Amount < 0)
            .Sum(t => Math.Abs(t.Amount.Amount));
        var net30 = inflows30 - outflows30;

        var forecast = await _forecasts.GetLatestAsync(tenantId, ct);
        var projected = forecast?.ProjectedBalance.Amount ?? totalBalance;

        var payables = await _invoices.GetAccountsPayableAsync(tenantId, ct);
        var pendingReview = await _invoices.GetPendingReviewAsync(tenantId, ct);
        var pendingPayables = payables
            .Concat(pendingReview)
            .Where(i => i.Total.Currency == currencyEnum)
            .Sum(i => i.Total.Amount);

        var categories = await _categories.ListByTenantAsync(tenantId, ct);
        var catNames = categories.ToDictionary(c => c.Id.Value, c => c.Name);
        var topExpenses = recent90
            .Where(t => t.Amount.Currency == currencyEnum && t.Amount.Amount < 0)
            .GroupBy(t => t.CategoryId?.Value)
            .Select(g => new
            {
                Name = g.Key.HasValue && catNames.TryGetValue(g.Key.Value, out var n) ? n : "Sem categoria",
                Amount = g.Sum(x => Math.Abs(x.Amount.Amount))
            })
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.Header().Column(h =>
                {
                    h.Item().Text("Fincheck — Dashboard Executivo").SemiBold().FontSize(20);
                    h.Item().Text($"Gerado em {DateTime.UtcNow:u}").FontSize(10).FontColor(Colors.Grey.Darken2);
                });
                page.Content().PaddingTop(16).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("KPIs").SemiBold().FontSize(14);
                    col.Item().Text($"Saldo total: {totalBalance:N2} {currency}");
                    col.Item().Text($"Runway: {runwayDays} dias");
                    col.Item().Text($"Burn mensal (est.): {monthlyBurn:N2} {currency}");
                    col.Item().Text($"Cash flow líquido (30d): {net30:N2} {currency}");
                    col.Item().Text($"Entradas (30d): {inflows30:N2} {currency}");
                    col.Item().Text($"Saídas (30d): {outflows30:N2} {currency}");
                    col.Item().Text($"Previsão (último forecast): {projected:N2} {currency}");
                    col.Item().Text($"Contas a pagar (aprovadas/pendentes): {pendingPayables:N2} {currency}");

                    col.Item().PaddingTop(8).Text("Top 5 categorias de despesa (90d)").SemiBold().FontSize(14);
                    if (topExpenses.Count == 0)
                    {
                        col.Item().Text("Sem despesas no período.").FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(3);
                                c.RelativeColumn(1);
                            });
                            table.Header(header =>
                            {
                                header.Cell().Text("Categoria").SemiBold();
                                header.Cell().AlignRight().Text("Montante").SemiBold();
                            });
                            foreach (var row in topExpenses)
                            {
                                table.Cell().Text(row.Name);
                                table.Cell().AlignRight().Text($"{row.Amount:N2} {currency}");
                            }
                        });
                    }
                });
                page.Footer().AlignCenter().Text("Confidencial — sócios / investidores");
            });
        }).GeneratePdf();

        return new ReportFile(
            $"executive_dashboard_{today:yyyyMMdd}.pdf",
            "application/pdf",
            bytes);
    }

    private static string NormalizeDescription(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return string.Empty;

        var tokens = description.Trim().ToLowerInvariant()
            .Split([' ', '\t', '-', '/', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.Length >= 3)
            .Take(3);
        return string.Join(' ', tokens);
    }
}
