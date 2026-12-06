// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Marks the documents of the desktop window: a request with <c>host=desktop</c> sets the cookie
/// <c>ni-host=desktop</c>, and
/// <see cref="IsDesktopDocument"/> reads query or cookie.</summary>
/// <remarks>Security: the marker only turns on page-side key guards and the clipboard bridge; it grants no access. A
/// browser that sets it
/// gets a page without reload keys, nothing more. HttpOnly, SameSite=Strict, Path=/; session cookie.
/// Sync: NetworkInspector.BaseApp/wwwroot/js/desktop-host.js (reads data-host on html).</remarks>
/// <param name="next">The next middleware.</param>
internal sealed class DesktopHostMarker(RequestDelegate next)
{
    /// <summary>The marker cookie.</summary>
    public const string CookieName = "ni-host";

    /// <summary>Sets the cookie for a marked request, then continues (so it rides on the <c>/start</c> redirect
    /// too).</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (string.Equals(context.Request.Query[DesktopAddresses.HostParameter], DesktopAddresses.HostValue,
            StringComparison.Ordinal))
        {
            context.Response.Cookies.Append(CookieName, DesktopAddresses.HostValue,
                new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true });
        }

        return next(context);
    }

    /// <summary><see langword="true"/> when this request belongs to a document of the desktop window.</summary>
    /// <param name="context">The request, or null (an interactive render without a request).</param>
    /// <returns>Whether the query or the cookie marks it.</returns>
    public static bool IsDesktopDocument(HttpContext? context)
    {
        if (context is null)
        {
            return false;
        }

        return string.Equals(context.Request.Query[DesktopAddresses.HostParameter], DesktopAddresses.HostValue,
            StringComparison.Ordinal)
            || string.Equals(context.Request.Cookies[CookieName], DesktopAddresses.HostValue, StringComparison.Ordinal);
    }
}
