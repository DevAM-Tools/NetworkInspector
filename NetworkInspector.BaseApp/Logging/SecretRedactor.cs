// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Logging;

/// <summary>Replaces the live secrets of this run (the access token, the unused start keys) with <c>***</c> in log
/// text.</summary>
/// <remarks>Thread safety: an immutable array replaced by compare-exchange on add or remove, read once per call; no
/// lock.
/// <para>Security: a framework may log a request URL that carries a start key; every diagnostic line passes here before
/// it reaches
/// the disk. Residual risk: a secret split across two lines is not found (the frameworks log one URL per line).</para>
/// <para>Perf: a clean line allocates nothing (the replace runs only when the text contains a secret).</para></remarks>
internal sealed class SecretRedactor
{
    /// <summary>The mask written in place of a secret.</summary>
    private const string _Mask = "***";

    /// <summary>The live secrets.</summary>
    private string[] _Secrets = [];

    /// <summary>Starts redacting <paramref name="secret"/>.</summary>
    /// <param name="secret">The secret; empty is ignored.</param>
    public void Add(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length == 0)
        {
            return;
        }

        while (true)
        {
            string[] current = Volatile.Read(ref _Secrets);
            string[] next = [.. current, secret];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Secrets, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>Stops redacting <paramref name="secret"/>.</summary>
    /// <param name="secret">The secret.</param>
    public void Remove(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        while (true)
        {
            string[] current = Volatile.Read(ref _Secrets);
            string[] next = Array.FindAll(current, known => !string.Equals(known, secret, StringComparison.Ordinal));
            if (next.Length == current.Length || ReferenceEquals(Interlocked.CompareExchange(ref _Secrets, next,
                current), current))
            {
                return;
            }
        }
    }

    /// <summary>The text with every live secret replaced; the same instance when it holds none.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The redacted text.</returns>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (string secret in Volatile.Read(ref _Secrets))
        {
            if (text.Contains(secret, StringComparison.Ordinal))
            {
                text = text.Replace(secret, _Mask, StringComparison.Ordinal);
            }
        }

        return text;
    }
}
