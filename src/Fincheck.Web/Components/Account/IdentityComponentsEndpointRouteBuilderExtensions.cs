using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using Fincheck.Web.Components.Account.Pages;
using Fincheck.Web.Components.Account.Pages.Manage;
using Fincheck.Infrastructure.Identity;

namespace Microsoft.AspNetCore.Routing;

internal static class IdentityComponentsEndpointRouteBuilderExtensions
{
    // These endpoints are required by the Identity Razor components defined in the /Components/Account/Pages directory of this project.
    public static IEndpointConventionBuilder MapAdditionalIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var accountGroup = endpoints.MapGroup("/Account");

        // Classic full-page POST login — Blazor enhanced EditForm posts often drop the auth cookie.
        accountGroup.MapPost("/PasswordLogin", async (
            HttpContext context,
            [FromServices] SignInManager<ApplicationUser> signInManager,
            [FromServices] ILoggerFactory loggerFactory,
            [FromForm] string email,
            [FromForm] string password,
            [FromForm] bool? rememberMe,
            [FromForm] string? returnUrl) =>
        {
            var logger = loggerFactory.CreateLogger("Account.PasswordLogin");
            email = (email ?? string.Empty).Trim();
            password ??= string.Empty;
            var persist = rememberMe == true;

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            {
                return TypedResults.LocalRedirect("~/Account/Login?error=invalid");
            }

            var result = await signInManager.PasswordSignInAsync(
                email,
                password,
                persist,
                lockoutOnFailure: false);

            if (result.Succeeded)
            {
                logger.LogInformation("User {Email} logged in.", email);
                return TypedResults.LocalRedirect($"~/{NormalizeReturnUrl(returnUrl)}");
            }

            if (result.RequiresTwoFactor)
            {
                var qs = QueryString.Create(new Dictionary<string, string?>
                {
                    ["returnUrl"] = NormalizeReturnUrl(returnUrl),
                    ["rememberMe"] = persist.ToString()
                });
                return TypedResults.LocalRedirect($"~/Account/LoginWith2fa{qs}");
            }

            if (result.IsLockedOut)
            {
                logger.LogWarning("User {Email} locked out.", email);
                return TypedResults.LocalRedirect("~/Account/Lockout");
            }

            logger.LogWarning("Invalid login attempt for {Email}.", email);
            return TypedResults.LocalRedirect("~/Account/Login?error=invalid");
        }).AllowAnonymous().DisableAntiforgery();

        // InteractiveServer layouts often omit <AntiforgeryToken /> after client navigations
        // (known Blazor antiforgery persistence issue). These form POSTs stay cookie-auth protected.
        accountGroup.MapPost("/PerformExternalLogin", (
            HttpContext context,
            [FromServices] SignInManager<ApplicationUser> signInManager,
            [FromForm] string provider,
            [FromForm] string returnUrl) =>
        {
            IEnumerable<KeyValuePair<string, StringValues>> query = [
                new("ReturnUrl", returnUrl),
                new("Action", ExternalLogin.LoginCallbackAction)];

            var redirectUrl = UriHelper.BuildRelative(
                context.Request.PathBase,
                "/Account/ExternalLogin",
                QueryString.Create(query));

            var properties = signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
            return TypedResults.Challenge(properties, [provider]);
        }).DisableAntiforgery();

        accountGroup.MapPost("/Logout", async (
            ClaimsPrincipal user,
            [FromServices] SignInManager<ApplicationUser> signInManager,
            [FromForm] string? returnUrl) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect("~" + NormalizeReturnUrlAsPath(returnUrl));
        }).DisableAntiforgery();

        var manageGroup = accountGroup.MapGroup("/Manage").RequireAuthorization();

        manageGroup.MapPost("/LinkExternalLogin", async (
            HttpContext context,
            [FromServices] SignInManager<ApplicationUser> signInManager,
            [FromForm] string provider) =>
        {
            // Clear the existing external cookie to ensure a clean login process
            await context.SignOutAsync(IdentityConstants.ExternalScheme);

            var redirectUrl = UriHelper.BuildRelative(
                context.Request.PathBase,
                "/Account/Manage/ExternalLogins",
                QueryString.Create("Action", ExternalLogins.LinkLoginCallbackAction));

            var properties = signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl, signInManager.UserManager.GetUserId(context.User));
            return TypedResults.Challenge(properties, [provider]);
        }).DisableAntiforgery();

        var loggerFactory = endpoints.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var downloadLogger = loggerFactory.CreateLogger("DownloadPersonalData");

        manageGroup.MapPost("/DownloadPersonalData", async (
            HttpContext context,
            [FromServices] UserManager<ApplicationUser> userManager,
            [FromServices] AuthenticationStateProvider authenticationStateProvider) =>
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user is null)
            {
                return Results.NotFound($"Unable to load user with ID '{userManager.GetUserId(context.User)}'.");
            }

            var userId = await userManager.GetUserIdAsync(user);
            downloadLogger.LogInformation("User with ID '{UserId}' asked for their personal data.", userId);

            // Only include personal data for download
            var personalData = new Dictionary<string, string>();
            var personalDataProps = typeof(ApplicationUser).GetProperties().Where(
                prop => Attribute.IsDefined(prop, typeof(PersonalDataAttribute)));
            foreach (var p in personalDataProps)
            {
                personalData.Add(p.Name, p.GetValue(user)?.ToString() ?? "null");
            }

            var logins = await userManager.GetLoginsAsync(user);
            foreach (var l in logins)
            {
                personalData.Add($"{l.LoginProvider} external login provider key", l.ProviderKey);
            }

            personalData.Add("Authenticator Key", (await userManager.GetAuthenticatorKeyAsync(user))!);
            var fileBytes = JsonSerializer.SerializeToUtf8Bytes(personalData);

            context.Response.Headers.TryAdd("Content-Disposition", "attachment; filename=PersonalData.json");
            return TypedResults.File(fileBytes, contentType: "application/json", fileDownloadName: "PersonalData.json");
        }).DisableAntiforgery();

        return accountGroup;
    }

    private static string NormalizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
            return "dashboard";

        returnUrl = returnUrl.Trim().TrimStart('~', '/');
        if (string.IsNullOrEmpty(returnUrl) ||
            returnUrl.StartsWith("Account/Login", StringComparison.OrdinalIgnoreCase) ||
            returnUrl.Contains("://", StringComparison.Ordinal))
        {
            return "dashboard";
        }

        return returnUrl;
    }

    /// <summary>Root-relative path with leading slash for LocalRedirect("~" + path).</summary>
    private static string NormalizeReturnUrlAsPath(string? returnUrl) =>
        "/" + NormalizeReturnUrl(returnUrl);
}
