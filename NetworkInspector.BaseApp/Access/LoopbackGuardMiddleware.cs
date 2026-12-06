// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>Refuses every request that did not come from this machine's own pages or from a local client, before any
/// body read.</summary>
/// <remarks>
/// Security: a web page in the user's browser can send requests to 127.0.0.1 (cross-site request) and a DNS name that
/// resolves to
/// 127.0.0.1 can carry a foreign Host (DNS rebinding). Mitigation: Host must be exactly <c>127.0.0.1:{port}</c> or
/// <c>localhost:{port}</c> with the port of this connection (400 otherwise, also when Host is missing or repeated);
/// every Origin
/// value, when present, must be <c>http://127.0.0.1:{port}</c> or <c>http://localhost:{port}</c> (403 otherwise;
/// <c>null</c> is
/// refused). The answers carry no body, close the connection, and log nothing (the header values are attacker text).
/// Rejected:
/// ASP.NET HostFiltering (cannot match a port chosen at run time). Residual risk: any local process can connect; the
/// optional access
/// token covers that.
/// <para>Perf: no allocation per request; the accepted authorities are cached per local port.</para>
/// <para>Thread safety: the cache is one immutable object swapped with <c>Volatile.Write</c>; a race builds it twice,
/// which is harmless.</para>
/// </remarks>
/// <param name="next">The next middleware.</param>
internal sealed class LoopbackGuardMiddleware(RequestDelegate next)
{
    /// <summary>The authorities of the last port seen; one port per process in practice.</summary>
    private Authorities? _Cached;

    /// <summary>Checks Host and Origin, then calls the next middleware.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the answer is written.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        Authorities own = _AuthoritiesFor(context.Connection.LocalPort);

        // Host: exactly one value, our IP authority (ordinal) or localhost authority (host part ignoring case).
        StringValues host = context.Request.Headers.Host;
        if (host.Count != 1 || !_IsOwn(host[0], own.Ip, own.Localhost) || !_IsLoopbackPeer(context.Connection
            .RemoteIpAddress))
        {
            return _RefuseAsync(context, StatusCodes.Status400BadRequest);
        }

        // Origin: absent passes (only non-browser clients omit it); each present value must be our own origin.
        StringValues origins = context.Request.Headers.Origin;
        for (int index = 0; index < origins.Count; index++)
        {
            if (!_IsOwn(origins[index], own.IpOrigin, own.LocalhostOrigin))
            {
                return _RefuseAsync(context, StatusCodes.Status403Forbidden);
            }
        }

        return next(context);
    }

    /// <summary>The cached authorities of a port, built once per port.</summary>
    /// <param name="port">The local port of the connection.</param>
    /// <returns>The authorities.</returns>
    private Authorities _AuthoritiesFor(int port)
    {
        Authorities? cached = Volatile.Read(ref _Cached);
        if (cached is not null && cached.Port == port)
        {
            return cached;
        }

        string text = port.ToString(CultureInfo.InvariantCulture);
        Authorities built = new(port, "127.0.0.1:" + text, "localhost:" + text, "http://127.0.0.1:" + text, "http://localhost:" + text);
        Volatile.Write(ref _Cached, built);
        return built;
    }

    /// <summary>Whether a value is the IP form (ordinal) or the localhost form (ignoring case).</summary>
    /// <param name="value">The header value.</param>
    /// <param name="ip">The IP form.</param>
    /// <param name="localhost">The localhost form.</param>
    /// <returns><see langword="true"/> when it is one of them.</returns>
    private static bool _IsOwn(string? value, string ip, string localhost) =>
        string.Equals(value, ip, StringComparison.Ordinal) || string.Equals(value, localhost, StringComparison
            .OrdinalIgnoreCase);

    /// <summary>Whether the peer is a loopback address (defense in depth: Kestrel binds loopback only).</summary>
    /// <param name="peer">The peer address.</param>
    /// <returns><see langword="true"/> for loopback.</returns>
    private static bool _IsLoopbackPeer(IPAddress? peer) => peer is not null && IPAddress.IsLoopback(peer);

    /// <summary>Answers with a status, no body, and a closed connection; the body is never read.</summary>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    /// <returns>A completed task.</returns>
    private static Task _RefuseAsync(HttpContext context, int status)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.Connection = "close";
        context.Response.ContentLength = 0;
        return Task.CompletedTask;
    }

    /// <summary>The accepted Host and Origin texts of one local port. Immutable.</summary>
    /// <param name="Port">The port.</param>
    /// <param name="Ip">The IP Host.</param>
    /// <param name="Localhost">The localhost Host.</param>
    /// <param name="IpOrigin">The IP Origin.</param>
    /// <param name="LocalhostOrigin">The localhost Origin.</param>
    private sealed record Authorities(int Port, string Ip, string Localhost, string IpOrigin, string LocalhostOrigin);
}
