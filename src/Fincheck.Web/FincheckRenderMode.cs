using Microsoft.AspNetCore.Components.Web;

namespace Fincheck.Web;

/// <summary>
/// Interactive Server without prerender avoids double OnInitializedAsync and
/// disposed DbContext races on Blazor circuits.
/// </summary>
public static class FincheckRenderMode
{
    public static readonly InteractiveServerRenderMode NoPrerender =
        new(prerender: false);
}
