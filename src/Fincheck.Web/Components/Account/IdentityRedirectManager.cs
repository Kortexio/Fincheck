using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;

namespace Fincheck.Web.Components.Account;

internal sealed class IdentityRedirectManager(NavigationManager navigationManager)
{
    public const string StatusCookieName = "Identity.StatusMessage";

    private static readonly CookieBuilder StatusCookieBuilder = new()
    {
        SameSite = SameSiteMode.Strict,
        HttpOnly = true,
        IsEssential = true,
        MaxAge = TimeSpan.FromSeconds(5),
    };

    /// <summary>
    /// Identity pages are static SSR. Interactive destinations (dashboard, etc.) need a full
    /// browser reload or the soft navigation never establishes a Blazor circuit.
    /// </summary>
    [DoesNotReturn]
    public void RedirectTo(string? uri)
    {
        uri = NormalizeLocalPath(uri);

        // forceLoad: hand off from static Identity pages to interactive routes reliably.
        navigationManager.NavigateTo(uri, forceLoad: true);
        throw new InvalidOperationException($"{nameof(IdentityRedirectManager)} can only be used during static rendering.");
    }

    [DoesNotReturn]
    public void RedirectTo(string uri, Dictionary<string, object?> queryParameters)
    {
        var path = NormalizeLocalPath(uri);
        var absolute = navigationManager.ToAbsoluteUri(path).GetLeftPart(UriPartial.Path);
        var newUri = navigationManager.GetUriWithQueryParameters(absolute, queryParameters);
        RedirectTo(newUri);
    }

    [DoesNotReturn]
    public void RedirectToWithStatus(string uri, string message, HttpContext context)
    {
        context.Response.Cookies.Append(StatusCookieName, message, StatusCookieBuilder.Build(context));
        RedirectTo(uri);
    }

    private string CurrentPath => navigationManager.ToAbsoluteUri(navigationManager.Uri).GetLeftPart(UriPartial.Path);

    [DoesNotReturn]
    public void RedirectToCurrentPage() => RedirectTo(CurrentPath);

    [DoesNotReturn]
    public void RedirectToCurrentPageWithStatus(string message, HttpContext context)
        => RedirectToWithStatus(CurrentPath, message, context);

    /// <summary>
    /// Returns a root-relative path safe for NavigateTo (e.g. "/dashboard" or "/Account/Login").
    /// Always includes a leading slash so it works even when the browser URL has no trailing slash
    /// (http://localhost:5188 vs http://localhost:5188/).
    /// </summary>
    public string NormalizeLocalPath(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return "/dashboard";

        uri = uri.Trim();

        if (Uri.TryCreate(uri, UriKind.Absolute, out var absolute))
        {
            var app = navigationManager.ToAbsoluteUri("/");
            if (!string.Equals(absolute.Authority, app.Authority, StringComparison.OrdinalIgnoreCase))
                return "/dashboard";

            uri = absolute.PathAndQuery;
        }
        else if (!Uri.IsWellFormedUriString(uri, UriKind.Relative))
        {
            try
            {
                uri = navigationManager.ToBaseRelativePath(uri);
            }
            catch (ArgumentException)
            {
                return "/dashboard";
            }
        }

        uri = uri.TrimStart('~');
        if (!uri.StartsWith('/'))
            uri = "/" + uri;

        if (uri is "/" or "")
            return "/dashboard";

        // Avoid bouncing back to auth screens after a successful sign-in.
        if (uri.StartsWith("/Account/Login", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("/Account/Register", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("/Account/Logout", StringComparison.OrdinalIgnoreCase))
        {
            return "/dashboard";
        }

        return uri;
    }
}
