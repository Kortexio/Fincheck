using Fincheck.Application.Abstractions;
using Fincheck.Application.Features.PublicApi;
using Fincheck.Infrastructure.Auth;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Fincheck.Web.Endpoints;

public static class PublicApiEndpoints
{
    public static IEndpointRouteBuilder MapPublicApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1")
            .RequireAuthorization(new AuthorizeAttribute
            {
                AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName
            })
            .DisableAntiforgery();

        api.MapGet("/health", (ITenantContext tenantContext) =>
        {
            if (!tenantContext.HasTenant)
                return Results.Unauthorized();

            return Results.Ok(new
            {
                status = "ok",
                tenantId = tenantContext.TenantId.Value
            });
        });

        api.MapGet("/accounts", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new PublicListAccountsQuery(), ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });
        });

        api.MapGet("/transactions", async (
            ISender sender,
            DateOnly? from,
            DateOnly? to,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new PublicListTransactionsQuery(from, to), ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });
        });

        api.MapGet("/invoices", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new PublicListInvoicesQuery(), ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error.Code, message = result.Error.Message });
        });

        return app;
    }

    /// <summary>
    /// Registers the ApiKey authentication scheme alongside Identity cookies.
    /// </summary>
    public static AuthenticationBuilder AddFincheckApiKeyAuthentication(this AuthenticationBuilder builder) =>
        builder.AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
            ApiKeyAuthenticationHandler.SchemeName,
            displayName: null,
            configureOptions: _ => { });
}
