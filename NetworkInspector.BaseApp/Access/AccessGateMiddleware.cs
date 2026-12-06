// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>Lets a request through when no token is required, or when it carries the token, a valid session cookie, or
/// a start key.</summary>
/// <remarks>
/// Security: with the setting on, every HTTP request (UI, REST, MCP) needs proof. Accepted proofs:
/// <c>Authorization: Bearer {token}</c>;
/// the cookie <c>ni-session</c> holding a live session id of this run (HttpOnly, SameSite=Strict, Path=/, a session
/// cookie, not
/// Secure because loopback http cannot carry Secure); <c>GET /start?key={start key}</c> once (opens a session, 302 to
/// /);
/// <c>POST /access</c> with the token in a form field (opens a session, 303 to /). A token in a query string is never
/// accepted (it
/// would land in browser history and logs). The cookie is never the token. 401 answers never echo what was presented; a
/// wrong token
/// is compared in the same fixed time as a right one. Rejected: a cookie holding the token; a persistent token file
/// (the owner's
/// rule). Residual risk: a local process that can read the user's browser profile or memory can take the session id of
/// a live run.
/// </remarks>
/// <param name="next">The next middleware.</param>
/// <param name="web">The web registrations of this run.</param>
internal sealed class AccessGateMiddleware(RequestDelegate next, WebRegistrations web)
{
    /// <summary>The cookie name.</summary>
    internal const string CookieName = "ni-session";

    /// <summary>The largest access form body: a one-field form.</summary>
    private const int _MaxFormBytes = 4_096;

    /// <summary>Decides one request.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the request was answered or passed on.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        AccessToken? token = web.Token;
        string path = context.Request.Path.Value ?? string.Empty;

        // (1) A start link: works once, opens a session; without the check it only leads home.
        if (string.Equals(path, "/start", StringComparison.Ordinal) && HttpMethods.IsGet(context.Request.Method))
        {
            await _StartAsync(context, token).ConfigureAwait(false);
            return;
        }

        // (2) No check: pass. (3) A live session cookie. (4) A bearer token.
        if (token is null || !token.IsOn || _HasSession(context) || _HasBearer(context, token))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // (5) The access form.
        if (string.Equals(path, "/access", StringComparison.Ordinal) && HttpMethods.IsPost(context.Request.Method))
        {
            await _FormAsync(context, token).ConfigureAwait(false);
            return;
        }

        // (6) No proof: agents get JSON, browsers the access page.
        if (path.StartsWith("/api/", StringComparison.Ordinal) || string.Equals(path, "/mcp", StringComparison.Ordinal))
        {
            await _AgentRefusalAsync(context).ConfigureAwait(false);
            return;
        }

        await AccessPage.WriteAsync(context, _DisplayName(), null).ConfigureAwait(false);
    }

    /// <summary>Consumes a start key, or redirects straight to <c>/</c> when the client already holds a live session of
    /// this run.</summary>
    /// <param name="context">The request.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>A task.</returns>
    private async Task _StartAsync(HttpContext context, AccessToken? token)
    {
        // Security: a window that already proved entry in this run (for example ShellWindow.OnProcessEnded reloading
        // its initial
        // /start?key=…&host=desktop address after a WebView renderer crash; DesktopHostMarker already renewed ni-host
        // upstream) keeps
        // its live session and goes straight to /, without touching the one-time key table. A client without a live
        // session of this run
        // still has to present an unused, unexpired start key.
        if (token is null || !token.IsOn || _HasSession(context) || web.StartLinks is not { } links || web
            .Sessions is not { } sessions)
        {
            context.Response.Redirect("/");
            return;
        }

        StringValues keys = context.Request.Query["key"];
        StartLinkResult result = links.TryConsume(keys.Count == 1 ? keys[0] : null);
        if (result.Outcome == StartLinkOutcome.Valid)
        {
            _OpenSession(context, sessions);
            context.Response.Redirect("/");
            return;
        }

        string name = _DisplayName();
        string sentence = result.Outcome switch
        {
            StartLinkOutcome.Used => Invariant($"This start link was already used. Enter the access token that {name} printed on standard output when it started."),
            StartLinkOutcome.Expired => result.Sentence ?? "This start link expired.",
            _ => Invariant($"This start link is not valid. Enter the access token that {name} printed on standard output when it started."),
        };
        await AccessPage.WriteAsync(context, name, sentence).ConfigureAwait(false);
    }

    /// <summary>Reads the access form; a matching token opens a session.</summary>
    /// <param name="context">The request.</param>
    /// <param name="token">The token.</param>
    /// <returns>A task.</returns>
    private async Task _FormAsync(HttpContext context, AccessToken token)
    {
        // The size before any byte is read: the form holds one field.
        if (context.Request.ContentLength is not { } length || length > _MaxFormBytes || !context.Request
            .HasFormContentType)
        {
            context.Response.StatusCode = context.Request.ContentLength > _MaxFormBytes
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status401Unauthorized;
            context.Response.ContentLength = 0;
            return;
        }

        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        StringValues presented = form["token"];
        if (presented.Count == 1 && token.Matches(presented[0]) && web.Sessions is { } sessions)
        {
            _OpenSession(context, sessions);
            context.Response.StatusCode = StatusCodes.Status303SeeOther;
            context.Response.Headers.Location = "/";
            return;
        }

        await AccessPage.WriteAsync(context, _DisplayName(), "The token does not match.").ConfigureAwait(false);
    }

    /// <summary>Opens a session and sets its cookie.</summary>
    /// <param name="context">The request.</param>
    /// <param name="sessions">The sessions.</param>
    private static void _OpenSession(HttpContext context, AccessSessions sessions)
    {
        // A session cookie (no Expires, no Max-Age); not Secure because loopback http cannot carry it.
        CookieOptions options = new() { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential =
            true };
        context.Response.Cookies.Append(CookieName, sessions.Open(), options);
    }

    /// <summary>Whether the request carries a live session cookie.</summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> when live.</returns>
    private bool _HasSession(HttpContext context) => web.Sessions is { } sessions && sessions.IsValid(context.Request
        .Cookies[CookieName]);

    /// <summary>Whether the request carries <c>Authorization: Bearer {token}</c> with the current token.</summary>
    /// <param name="context">The request.</param>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    private static bool _HasBearer(HttpContext context, AccessToken token)
    {
        StringValues headers = context.Request.Headers.Authorization;
        if (headers.Count != 1 || headers[0] is not { } value || value.Length < 7 || !value.StartsWith("Bearer ",
            StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return token.Matches(value.AsSpan(7).Trim());
    }

    /// <summary>The 401 JSON answer of an agent request.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    private async Task _AgentRefusalAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.ContentType = "application/json; charset=utf-8";
        string message = Invariant($"This application requires an access token: send Authorization: Bearer <token>. {_DisplayName()} printed it on standard output when it started.");
        string body = "{\"ok\":false,\"error\":{\"code\":\"NotAllowed\",\"message\":" + JsonSerializer.Serialize(message) + ",\"parameter\":null}}";
        await context.Response.WriteAsync(body, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>The application's display name.</summary>
    /// <returns>The name.</returns>
    private string _DisplayName()
    {
        if (web.Composition is { } composition)
        {
            return composition.Identity.DisplayName;
        }

        return "The application";
    }
}
