using Fincheck.Application.Features.Invoices;
using Fincheck.Application.Features.Reports;
using MediatR;

namespace Fincheck.Web.Endpoints;

public static class FincheckApiEndpoints
{
    public static IEndpointRouteBuilder MapFincheckApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapPost("/invoices/{id:guid}/approve", async (Guid id, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new ApproveInvoiceCommand(id), ct);
            return result.IsSuccess
                ? Results.Ok()
                : Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });
        });

        api.MapPost("/invoices/{id:guid}/reject", async (Guid id, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new RejectInvoiceCommand(id), ct);
            return result.IsSuccess
                ? Results.Ok()
                : Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });
        });

        api.MapGet("/reports/transactions.csv", async (
            ISender sender,
            DateOnly? from,
            DateOnly? to,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new ExportTransactionsCommand("csv", from, to), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        api.MapGet("/reports/cashflow.pdf", async (
            ISender sender,
            DateOnly? periodStart,
            DateOnly? periodEnd,
            CancellationToken ct) =>
        {
            var end = periodEnd ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var start = periodStart ?? end.AddMonths(-1);
            var result = await sender.Send(new ExportMonthlyCashFlowReportCommand(start, end), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        return app;
    }
}
