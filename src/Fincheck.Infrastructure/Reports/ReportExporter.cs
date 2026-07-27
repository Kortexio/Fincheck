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
    private readonly IBankTransactionRepository _transactions;
    private readonly IBankAccountRepository _accounts;
    private readonly ICategoryRepository _categories;
    private readonly ICashFlowForecastRepository _forecasts;

    static ReportExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReportExporter(
        IBankTransactionRepository transactions,
        IBankAccountRepository accounts,
        ICategoryRepository categories,
        ICashFlowForecastRepository forecasts)
    {
        _transactions = transactions;
        _accounts = accounts;
        _categories = categories;
        _forecasts = forecasts;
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
}
