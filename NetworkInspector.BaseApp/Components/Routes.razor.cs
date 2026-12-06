// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components;

/// <summary>The router of a window; it also hands the window's session id to its <see cref="WindowSession"/>.</summary>
public partial class Routes
{
    /// <summary>The session id the document request carried, or null.</summary>
    [Parameter]
    public string? SessionId { get; set; }

    /// <summary>The window's session.</summary>
    [Inject]
    private WindowSession _Window { get; set; } = null!;

    /// <summary>Stores the session id.</summary>
    protected override void OnInitialized() => _Window.SessionId = SessionId;
}

/// <summary>The access session of one window: the id of the <c>ni-session</c> cookie it entered with, or
/// null.</summary>
/// <remarks>Registered scoped: one per circuit, so one per window. Thread safety: written once by <see cref="Routes"/>
/// at circuit
/// start, read by the circuit's own calls; no lock needed.</remarks>
/// <param name="web">The web registrations.</param>
internal sealed class WindowSession(WebRegistrations web)
{
    /// <summary>The session id of this window, or null when it entered while the check was off.</summary>
    public string? SessionId { get; set; }

    /// <summary>Runs <paramref name="call"/> with this window's session reserved, so a token rotation inside it spares
    /// this window.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="call">The call, for example the UI's run of <c>access.token.rotate</c>.</param>
    /// <returns>The call's result.</returns>
    public async ValueTask<T> RunKeepingSessionAsync<T>(Func<ValueTask<T>> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        using IDisposable lease = web.Sessions?.ReserveKeep(SessionId) ?? NullLease.Instance;
        return await call().ConfigureAwait(false);
    }

    /// <summary>A lease that does nothing (no sessions without a listener).</summary>
    private sealed class NullLease : IDisposable
    {
        /// <summary>The one instance.</summary>
        internal static NullLease Instance { get; } = new();

        /// <summary>Nothing.</summary>
        public void Dispose()
        {
            // No reservation was made.
        }
    }
}
