// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>The fixed page that asks for the access token: no script, no external resource. Stateless;
/// thread-safe.</summary>
internal static class AccessPage
{
    /// <summary>Writes the page with status 401.</summary>
    /// <param name="context">The request.</param>
    /// <param name="displayName">The application's display name.</param>
    /// <param name="sentence">Why the page shows (a used or expired start link, a wrong token), or null.</param>
    /// <returns>A task that completes when the page is written.</returns>
    public static async Task WriteAsync(HttpContext context, string displayName, string? sentence)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        string name = WebUtility.HtmlEncode(displayName);
        string reason = sentence is null
            ? string.Empty
            : Invariant($"<p data-access-sentence>{WebUtility.HtmlEncode(sentence)}</p>");
        string html = Invariant($"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8" /><title>{name}</title></head>
            <body><main data-access-page>
            <h1>Access token required</h1>
            {reason}
            <p>The token is printed on standard output when the application starts; the Settings page of an open window shows it.</p>
            <form method="post" action="/access"><label>Access token <input type="password" name="token" autocomplete="off" /></label>
            <button type="submit">Enter</button></form>
            </main></body></html>
            """);
        await context.Response.WriteAsync(html, context.RequestAborted).ConfigureAwait(false);
    }
}
