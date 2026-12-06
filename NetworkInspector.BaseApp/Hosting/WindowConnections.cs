// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>
/// The open connections of the application's windows (the requests below <c>/_blazor</c>, among them each window's
/// long-lived
/// circuit connection). At the stop they are aborted, and a window that tries to reconnect is refused, so an open
/// window does not
/// hold the shutdown for the whole drain wait.
/// </summary>
/// <remarks>
/// Why: the host's graceful stop waits for every open connection until <c>agent.requestTime</c> ends; a window's
/// circuit stays open
/// as long as the window does, so every exit with an open window took that whole wait. Agent requests keep their drain.
/// <para>Invariant: no abort reaches a request's <see cref="HttpContext"/> after its request ended. The server disposes
/// and reuses
/// a context once its pipeline returned, and <see cref="HttpContext.Abort"/> then throws (or, on a reused context,
/// would abort an
/// unrelated request). Each open request is one registration on one stop token; <see cref="Leave"/> disposes it, and
/// disposing a
/// registration waits for its callback when that callback runs, so an abort either finishes before the request leaves
/// or never
/// starts. Rejected: a set of open contexts that the stop walks (a request could end between the walk's read and its
/// abort).</para>
/// <para>Thread safety: one <see cref="CancellationTokenSource"/> (thread-safe registration and cancel) and an
/// interlocked count;
/// a request that enters while the stop begins is caught by the re-check after its registration.</para>
/// </remarks>
internal sealed class WindowConnections : IDisposable
{
    /// <summary>The path below which the windows connect.</summary>
    internal const string Path = "/_blazor";

    /// <summary>Cancelled once the stop began; its callbacks abort the open window requests. Disposed with this object
    /// after the host
    /// stopped (no request enters then).</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The open window requests.</summary>
    private int _Count;

    /// <summary>1 after <see cref="Dispose"/>.</summary>
    private int _Disposed;

    /// <summary>The number of open window requests.</summary>
    public int Count => Volatile.Read(ref _Count);

    /// <summary>Registers a window request; refused once the stop began.</summary>
    /// <param name="context">The request.</param>
    /// <param name="entry">The request's registration, handed back to <see cref="Leave"/> when the request ends;
    /// default when
    /// refused.</param>
    /// <returns><see langword="false"/> when the application is stopping.</returns>
    public bool TryEnter(HttpContext context, out CancellationTokenRegistration entry)
    {
        ArgumentNullException.ThrowIfNull(context);
        entry = default;
        if (_Stop.IsCancellationRequested)
        {
            return false;
        }

        entry = _Stop.Token.Register(static state => ((HttpContext)state!).Abort(),
            context); // Non-null: the state is the context.
        _ = Interlocked.Increment(ref _Count);

        // The stop may have begun between the check and the registration: the callback then already aborted the
        // request.
        if (_Stop.IsCancellationRequested)
        {
            Leave(entry);
            entry = default;
            return false;
        }

        return true;
    }

    /// <summary>Forgets a window request that ended; call it before the request's pipeline returns.</summary>
    /// <param name="entry">The registration of <see cref="TryEnter"/>.</param>
    /// <remarks>Blocks only while the stop is aborting this very request (the abort is a quick server call).</remarks>
    public void Leave(CancellationTokenRegistration entry)
    {
        entry.Dispose();
        _ = Interlocked.Decrement(ref _Count);
    }

    /// <summary>Refuses new window requests and aborts every open one; called right before the host stops.</summary>
    public void CloseAll() => _Stop.Cancel();

    /// <summary>Releases the stop token; call it once the host stopped. A later <see cref="TryEnter"/> is refused, as
    /// after
    /// <see cref="CloseAll"/>.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 0)
        {
            _Stop.Cancel();
            _Stop.Dispose();
        }
    }
}

/// <summary>Tracks the window requests in <see cref="WindowConnections"/> and answers 503 to one that arrives during
/// the stop.</summary>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="web">The registrations that hold the connections.</param>
internal sealed class WindowConnectionMiddleware(RequestDelegate next, WebRegistrations web)
{
    /// <summary>Runs one request.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(WindowConnections.Path, StringComparison.Ordinal))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        WindowConnections connections = web.Connections;
        if (!connections.TryEnter(context, out CancellationTokenRegistration entry))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            connections.Leave(entry);
        }
    }
}
