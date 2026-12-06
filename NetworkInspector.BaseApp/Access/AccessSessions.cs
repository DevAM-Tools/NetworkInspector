// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>The valid session ids of this run; an id is a random cookie value that proves a window entered with a start
/// key or the
/// token. Ids end with the run and with every replacement of the token.</summary>
/// <remarks>
/// Thread safety: the ids are one immutable array replaced by compare-exchange (writes are rare: one per window that
/// enters);
/// <see cref="IsValid"/> reads the array once without a lock. The kept reservation is one reference exchanged
/// atomically.
/// <para>Security: the id is 32 random bytes and is not the token, so a cookie that a desktop WebView keeps on disk is
/// worthless after
/// a restart or a Rotate. <see cref="IsValid"/> compares against every stored id in fixed time and never stops early.
/// At most 64 ids
/// stay (tuning constant: a user opens a handful of windows; a flood by a client that holds the token cannot make every
/// request scan
/// an unbounded list); a 65th entry ends the oldest id.</para>
/// </remarks>
internal sealed class AccessSessions
{
    /// <summary>The most live ids.</summary>
    internal const int MaxSessions = 64;

    /// <summary>The live ids, oldest first.</summary>
    private string[] _Ids = [];

    /// <summary>The id the next rotation spares, or null.</summary>
    private string? _Keep;

    /// <summary>Creates, remembers, and returns a new session id (43-character base64url).</summary>
    /// <returns>The id.</returns>
    public string Open()
    {
        Span<byte> random = stackalloc byte[32];
        RandomNumberGenerator.Fill(random);
        string id = Base64Url.EncodeToString(random);
        while (true)
        {
            string[] current = Volatile.Read(ref _Ids);
            string[] next = current.Length < MaxSessions
                ? [.. current, id]
                : [.. current[1..], id];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Ids, next, current), current))
            {
                return id;
            }
        }
    }

    /// <summary>Tells whether <paramref name="id"/> is a live session id; null, empty, or longer than 64 characters is
    /// not.</summary>
    /// <param name="id">The cookie value.</param>
    /// <returns><see langword="true"/> when live.</returns>
    public bool IsValid(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64)
        {
            return false;
        }

        // Every stored id is compared, a match does not stop the loop: the time does not tell which entry matched.
        bool found = false;
        foreach (string live in Volatile.Read(ref _Ids))
        {
            found |= CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(live.AsSpan()), MemoryMarshal
                .AsBytes(id.AsSpan()));
        }

        return found;
    }

    /// <summary>Ends every session; called when the check is switched off and at the end of the run.</summary>
    public void EndAll() => Volatile.Write(ref _Ids, []);

    /// <summary>Ends every session except <paramref name="keepId"/> (when it is live); called by a rotation.</summary>
    /// <param name="keepId">The id to keep, or null.</param>
    public void EndAllExcept(string? keepId)
    {
        while (true)
        {
            string[] current = Volatile.Read(ref _Ids);
            string[] next = keepId is not null && Array.Exists(current, id => string.Equals(id, keepId, StringComparison
                .Ordinal))
                ? [keepId]
                : [];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Ids, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>Reserves <paramref name="sessionId"/> as the session the next rotation spares; dispose the lease when
    /// the call
    /// returned. One reservation at a time: a second one replaces the first.</summary>
    /// <param name="sessionId">The window's id, or null.</param>
    /// <returns>The lease; disposing it clears an untaken reservation of this id.</returns>
    public IDisposable ReserveKeep(string? sessionId)
    {
        _ = Interlocked.Exchange(ref _Keep, sessionId);
        return new Lease(this, sessionId);
    }

    /// <summary>Returns and clears the reserved session id; null when none was reserved.</summary>
    /// <returns>The id, or null.</returns>
    public string? TakeKeep() => Interlocked.Exchange(ref _Keep, null);

    /// <summary>Clears a reservation that is still this lease's.</summary>
    /// <param name="owner">The sessions.</param>
    /// <param name="sessionId">The reserved id.</param>
    private sealed class Lease(AccessSessions owner, string? sessionId) : IDisposable
    {
        /// <summary>Clears the reservation when it is still this one.</summary>
        public void Dispose() => _ = Interlocked.CompareExchange(ref owner._Keep, null, sessionId);
    }
}
