// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>The outcome of a start key.</summary>
internal enum StartLinkOutcome : byte
{
    /// <summary>Valid; now used.</summary>
    Valid,

    /// <summary>Never issued (or forgotten by a token change).</summary>
    Unknown,

    /// <summary>Used before.</summary>
    Used,

    /// <summary>Older than <c>access.startLinkLifetime</c>.</summary>
    Expired,
}

/// <summary>The outcome of a start key with the hit sentence of an expired one.</summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="Sentence">The hit sentence of <c>access.startLinkLifetime</c> for
/// <see cref="StartLinkOutcome.Expired"/>, else null.</param>
internal readonly record struct StartLinkResult(StartLinkOutcome Outcome, string? Sentence);

/// <summary>Issues and consumes single-use start keys; a key works once and only within
/// <c>access.startLinkLifetime</c>.</summary>
/// <remarks>
/// Thread safety: a <see cref="Lock"/> around a small dictionary (keys issued by the application only: one per window
/// it opens); the
/// redactor is updated outside the lock.
/// <para>Security: the key sits in the address line on standard output and in the address the window opens; it is
/// memory only, never
/// the token, redacted from logs, valid once and only for the lifetime, so a copy of the link after the window entered
/// is worthless.
/// Residual risk: a process that reads standard output or the browser history before the window uses the link can enter
/// first.</para>
/// </remarks>
/// <param name="time">The clock.</param>
/// <param name="lifetime">Live <c>access.startLinkLifetime</c>.</param>
/// <param name="redactor">The redactor of the live secrets.</param>
internal sealed class StartLinks(TimeProvider time, Limit lifetime, SecretRedactor redactor)
{
    /// <summary>Guards <see cref="_Keys"/> and <see cref="_Retired"/>; collection operations only.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The most removed keys that stay redacted.</summary>
    private const int _MaxRetired = 16;

    /// <summary>The keys with their issue time and whether they were used.</summary>
    private readonly Dictionary<string, (DateTimeOffset Issued, bool Used)> _Keys = new(StringComparer.Ordinal);

    /// <summary>Keys that left <see cref="_Keys"/> (expired) and stay redacted, oldest first; bounded by
    /// <see cref="_MaxRetired"/>.</summary>
    /// <remarks>Security: the framework writes the request line of <c>/start?key=…</c> again when the request finishes,
    /// after the
    /// key was consumed or found expired; a key removed from the redactor at once would reach the log file in that
    /// line. Threat: a
    /// start key on disk. Mitigation: a key stays redacted while it is in <see cref="_Keys"/> (a used key until its
    /// lifetime ends)
    /// and then among the last retired keys. Rejected: never removing (the redactor would grow with every key).
    /// Residual risk: a
    /// line about a key retired 16 keys ago is written in clear; such a key opens nothing.</remarks>
    private readonly Queue<string> _Retired = new(_MaxRetired + 1);

    /// <summary>Issues a new key (32 random bytes, base64url) stamped with the current time.</summary>
    /// <returns>The key.</returns>
    public string Issue()
    {
        Span<byte> random = stackalloc byte[32];
        RandomNumberGenerator.Fill(random);
        string key = Base64Url.EncodeToString(random);
        DateTimeOffset now = time.GetUtcNow();
        lock (_Lock)
        {
            _Keys[key] = (now, false);
        }

        redactor.Add(key);
        return key;
    }

    /// <summary>Consumes <paramref name="key"/>: valid once, inside the lifetime; removes expired keys on the
    /// way.</summary>
    /// <param name="key">The key from the start link.</param>
    /// <returns>The outcome; <see cref="StartLinkOutcome.Expired"/> carries the hit sentence.</returns>
    public StartLinkResult TryConsume(string? key)
    {
        DateTimeOffset now = time.GetUtcNow();
        long ceiling = lifetime.Ceiling;
        List<string> expired = [];
        List<string> forgotten = [];
        StartLinkResult result = new(StartLinkOutcome.Unknown, null);
        lock (_Lock)
        {
            foreach (KeyValuePair<string, (DateTimeOffset Issued, bool Used)> entry in _Keys)
            {
                double age = (now - entry.Value.Issued).TotalMilliseconds;
                if (age > ceiling && !string.Equals(entry.Key, key, StringComparison.Ordinal))
                {
                    expired.Add(entry.Key);
                }
            }

            foreach (string old in expired)
            {
                _ = _Keys.Remove(old);
            }

            if (key is not null && _Keys.TryGetValue(key, out (DateTimeOffset Issued, bool Used) found))
            {
                double age = (now - found.Issued).TotalMilliseconds;
                if (found.Used)
                {
                    result = new StartLinkResult(StartLinkOutcome.Used, null);
                }
                else if (age > ceiling)
                {
                    _ = _Keys.Remove(key);
                    expired.Add(key);
                    result = new StartLinkResult(StartLinkOutcome.Expired, _ExpiredSentence((long)age));
                }
                else
                {
                    _Keys[key] = found with { Used = true };
                    result = new StartLinkResult(StartLinkOutcome.Valid, null);
                }
            }

            // Expired keys retire; the oldest retired keys beyond the bound leave the redactor.
            foreach (string old in expired)
            {
                _Retired.Enqueue(old);
            }

            while (_Retired.Count > _MaxRetired)
            {
                forgotten.Add(_Retired.Dequeue());
            }
        }

        foreach (string old in forgotten)
        {
            redactor.Remove(old);
        }

        return result;
    }

    /// <summary>Forgets every key, used or not; called when the token is replaced or forgotten.</summary>
    public void Clear()
    {
        string[] keys;
        lock (_Lock)
        {
            keys = [.. _Keys.Keys, .. _Retired];
            _Keys.Clear();
            _Retired.Clear();
        }

        foreach (string key in keys)
        {
            redactor.Remove(key);
        }
    }

    /// <summary>The hit sentence of an expired key.</summary>
    /// <param name="ageMs">The age in milliseconds.</param>
    /// <returns>The sentence.</returns>
    private string _ExpiredSentence(long ageMs) =>
        BaseAppLimits.HitMessage(lifetime, Invariant($"The start link is {lifetime.Definition.Format(LimitValue.Of(ageMs))} old"));
}
