using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Features.Banking;
using Fincheck.Application.Features.Invoices;
using Fincheck.Application.Features.Reports;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Fincheck.Infrastructure.Payments;
using Fincheck.Infrastructure.Security;
using MediatR;
using Microsoft.Extensions.Options;

namespace Fincheck.Web.Endpoints;

public static class FincheckApiEndpoints
{
    public static IEndpointRouteBuilder MapFincheckApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api")
            .RequireAuthorization()
            .DisableAntiforgery();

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

        api.MapGet("/reports/fixed-costs.xlsx", async (
            ISender sender,
            DateOnly? periodStart,
            DateOnly? periodEnd,
            CancellationToken ct) =>
        {
            var end = periodEnd ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var start = periodStart ?? end.AddMonths(-1);
            var result = await sender.Send(new ExportFixedCostReportCommand(start, end), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        api.MapGet("/reports/toc.csv", async (
            ISender sender,
            DateOnly? periodStart,
            DateOnly? periodEnd,
            CancellationToken ct) =>
        {
            var end = periodEnd ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var start = periodStart ?? end.AddMonths(-1);
            var result = await sender.Send(new ExportAccountantTocReportCommand(start, end), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        api.MapGet("/reports/forecast.pdf", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new ExportForecastReportCommand("pdf", 3), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        api.MapGet("/reports/forecast.xlsx", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new ExportForecastReportCommand("xlsx", 3), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        api.MapGet("/reports/executive-dashboard.pdf", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new ExportExecutiveDashboardCommand(), ct);
            if (result.IsFailure)
                return Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        app.MapPost("/api/webhooks/mollie", async (
            HttpRequest request,
            MollieSubscriptionGateway mollie,
            ITenantRepository tenants,
            IUnitOfWork uow,
            TenantContext tenantContext,
            IOptions<MollieOptions> mollieOptions,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("MollieWebhook");

            var expectedSecret = mollieOptions.Value.WebhookSecret;
            if (!string.IsNullOrWhiteSpace(expectedSecret))
            {
                var provided = request.Headers["X-Mollie-Signature"].ToString();
                if (string.IsNullOrEmpty(provided))
                    provided = request.Query["signature"].ToString();

                if (!string.Equals(provided, expectedSecret, StringComparison.Ordinal))
                {
                    logger.LogWarning("Mollie webhook: invalid or missing signature.");
                    return Results.Unauthorized();
                }
            }

            var id = request.Form.TryGetValue("id", out var formId)
                ? formId.ToString()
                : request.Query["id"].ToString();

            if (string.IsNullOrWhiteSpace(id))
            {
                using var reader = new StreamReader(request.Body);
                var body = await reader.ReadToEndAsync(ct);
                if (body.Contains("id=", StringComparison.Ordinal))
                {
                    var part = body.Split('&').FirstOrDefault(p => p.StartsWith("id=", StringComparison.OrdinalIgnoreCase));
                    id = part?["id=".Length..];
                }
            }

            if (string.IsNullOrWhiteSpace(id))
                return Results.BadRequest(new { error = "Missing payment id." });

            var payment = await mollie.GetPaymentAsync(id, ct);
            if (payment is null)
            {
                logger.LogWarning("Mollie webhook: payment {PaymentId} not found.", id);
                return Results.Ok();
            }

            if (!string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogInformation("Mollie webhook: payment {PaymentId} status={Status}", id, payment.Status);
                return Results.Ok();
            }

            var tenantIdRaw = payment.Metadata?.TenantId;
            var planName = payment.Metadata?.Plan;
            if (string.IsNullOrWhiteSpace(tenantIdRaw)
                || !Guid.TryParse(tenantIdRaw, out var tenantGuid)
                || string.IsNullOrWhiteSpace(planName)
                || !Enum.TryParse<SubscriptionPlan>(planName, ignoreCase: true, out var plan))
            {
                logger.LogWarning("Mollie webhook: missing metadata on payment {PaymentId}", id);
                return Results.Ok();
            }

            var tenant = await tenants.GetByIdAsync(TenantId.From(tenantGuid), ct);
            if (tenant is null)
            {
                logger.LogWarning("Mollie webhook: tenant {TenantId} not found.", tenantGuid);
                return Results.Ok();
            }

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            tenant.ChangePlan(plan);
            tenant.Activate();
            await uow.SaveChangesAsync(ct);
            logger.LogInformation("Mollie webhook: tenant {TenantId} plan set to {Plan}", tenant.Id.Value, plan);
            return Results.Ok();
        }).AllowAnonymous().DisableAntiforgery();

        app.MapPost("/api/webhooks/banking/{provider}", async (
            string provider,
            HttpRequest request,
            ISender sender,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("BankingWebhook");
            using var reader = new StreamReader(request.Body);
            var payload = await reader.ReadToEndAsync(ct);

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in request.Headers)
                headers[header.Key] = header.Value.ToString();

            try
            {
                var result = await sender.Send(
                    new ProcessBankWebhookCommand(provider, payload, headers),
                    ct);

                if (result.IsFailure)
                {
                    logger.LogWarning(
                        "Banking webhook ({Provider}) failed: {Code} {Message}",
                        provider,
                        result.Error.Code,
                        result.Error.Message);
                    return Results.Ok(new { synced = 0, message = result.Error.Message });
                }

                if (result.Value.Synced == 0
                    && !string.IsNullOrWhiteSpace(result.Value.Message)
                    && result.Value.Message.Contains("Invalid", StringComparison.OrdinalIgnoreCase))
                {
                    logger.LogWarning(
                        "Banking webhook ({Provider}): {Message}",
                        provider,
                        result.Value.Message);
                }
                else
                {
                    logger.LogInformation(
                        "Banking webhook ({Provider}): synced={Synced} message={Message}",
                        provider,
                        result.Value.Synced,
                        result.Value.Message);
                }

                return Results.Ok(new { synced = result.Value.Synced, message = result.Value.Message });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Banking webhook ({Provider}) threw unexpectedly.", provider);
                return Results.Ok(new { synced = 0, message = "Webhook processing failed." });
            }
        }).AllowAnonymous().DisableAntiforgery();

        return app;
    }
}
