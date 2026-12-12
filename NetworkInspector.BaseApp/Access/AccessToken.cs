// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>The access token of this run: exists only while the check is on, lives in memory only, is printed on
/// standard output,
/// compared in fixed time, and replaced by Rotate.</summary>
/// <remarks>
/// Thread safety: the token byte array (the 43 ASCII characters of the base64url text) is guarded by one short
/// <see cref="Lock"/> (<see cref="_Change"/>) across <see cref="SwitchOn"/>, <see cref="TryRotate"/>,
/// <see cref="SwitchOff"/>, <see cref="TryRead"/>, and <see cref="Matches"/> so retired arrays are never zeroed while
/// a reader still uses them; <see cref="IsOn"/> is one volatile read. No I/O runs under <see cref="_Change"/>: the
/// output line is written after that lock is released, under a second lock that only orders the lines and prints the
/// token current at that moment, so the last line on standard output is always the live token. I/O under that second
/// lock is intended: it guards nothing else and one short line is written.
/// <para>Security: the token grants control of the application. It is never written to a file, a log, a message, a
/// command log, the
/// journal, an attach record, an address, or an error text; the <see cref="SecretRedactor"/> learns the live value and
/// forgets the old
/// one. The standard output line is the one way the user learns it. Residual risk: whoever started the process can
/// capture its
/// standard output; a memory dump shows the token; the old array is overwritten with zeros when it is replaced, a best
/// effort that
/// cannot reach copies the runtime made.</para>
/// </remarks>
/// <param name="output">Standard output of the run.</param>
/// <param name="redactor">The redactor of the live secrets.</param>
/// <param name="messages">Where a failed output line is reported (without the token).</param>
internal sealed class AccessToken(TextWriter output, SecretRedactor redactor, IMessageSink messages)
{
    #region State

    /// <summary>The length of the token text: 32 bytes in base64url without padding.</summary>
    internal const int Length = 43;

    /// <summary>The longest presented text compared (longer never matches without a comparison).</summary>
    private const int _MaxPresented = 64;

    /// <summary>Guards the replacement of the token (no I/O inside).</summary>
    private readonly Lock _Change = new();

    /// <summary>Orders the output lines.</summary>
    private readonly Lock _Output = new();

    /// <summary>The token bytes, or null while the check is off.</summary>
    private byte[]? _Token;

    /// <summary>1 after a failed output line was reported.</summary>
    private int _OutputFailed;

    /// <summary>Raised, outside every lock, after the token was replaced (<see langword="true"/>) or forgotten
    /// (<see langword="false"/>).</summary>
    public event Action<bool>? Replaced;

    /// <summary>Whether the check is on, that is, whether a token exists. One volatile read.</summary>
    public bool IsOn => Volatile.Read(ref _Token) is not null;

    #endregion

    #region Change

    /// <summary>Generates a token when none exists and writes <c>Access token: {token}</c>; does nothing when
    /// on.</summary>
    public void SwitchOn()
    {
        lock (_Change)
        {
            if (_Token is not null)
            {
                return;
            }

            _Publish(_Generate());
        }

        _WriteLine(WebMessages.AccessTokenLine);
    }

    /// <summary>Forgets the token (zeroed, removed from the redactor) and raises <see cref="Replaced"/>; does nothing
    /// when off.</summary>
    public void SwitchOff()
    {
        lock (_Change)
        {
            if (_Token is null)
            {
                return;
            }

            _Publish(null);
        }

        Replaced?.Invoke(false);
    }

    /// <summary>Replaces the token, writes <c>Access token rotated: {token}</c>, and raises
    /// <see cref="Replaced"/>.</summary>
    /// <returns><see langword="false"/> when the check is off (there is nothing to rotate).</returns>
    public bool TryRotate()
    {
        lock (_Change)
        {
            if (_Token is null)
            {
                return false;
            }

            _Publish(_Generate());
        }

        _WriteLine(WebMessages.AccessTokenRotatedLine);
        Replaced?.Invoke(true);
        return true;
    }

    /// <summary>A new token: 32 random bytes as base64url text.</summary>
    /// <returns>The 43 ASCII bytes.</returns>
    private static byte[] _Generate()
    {
        Span<byte> random = stackalloc byte[32];
        RandomNumberGenerator.Fill(random);
        byte[] token = new byte[Length];
        _ = Base64Url.EncodeToUtf8(random, token);
        CryptographicOperations.ZeroMemory(random);
        return token;
    }

    /// <summary>Publishes a token (or none), zeroes the old one, and updates the redactor; the caller holds
    /// <see cref="_Change"/>.</summary>
    /// <param name="next">The new token, or null.</param>
    private void _Publish(byte[]? next)
    {
        byte[]? old = _Token;
        Volatile.Write(ref _Token, next);
        if (next is not null)
        {
            redactor.Add(Encoding.ASCII.GetString(next));
        }

        if (old is not null)
        {
            redactor.Remove(Encoding.ASCII.GetString(old));
            CryptographicOperations.ZeroMemory(old);
        }
    }

    /// <summary>Writes the token line of the token current now; a failed write is one Warning without the
    /// token.</summary>
    /// <param name="prefix">The line start.</param>
    private void _WriteLine(string prefix)
    {
        lock (_Output)
        {
            if (!TryRead(out string? token))
            {
                return;
            }

            try
            {
                output.WriteLine(prefix + token);
                output.Flush();
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException)
            {
                // A closed standard output must not stop the application; the token stays usable through the Settings
                // page.
                if (Interlocked.Exchange(ref _OutputFailed, 1) == 0)
                {
                    messages.Emit(MessageType.Warning, "Access token",
                        Invariant($"The access token could not be written to standard output: {exception.Message}. Show it on the Settings page."));
                }
            }
        }
    }

    #endregion

    #region Read

    /// <summary>Returns the token text for the Settings page or an authorised command.</summary>
    /// <param name="token">The 43-character base64url token.</param>
    /// <returns><see langword="false"/> when the check is off.</returns>
    public bool TryRead([NotNullWhen(true)] out string? token)
    {
        lock (_Change)
        {
            byte[]? bytes = _Token;
            token = bytes is null
                ? null
                : Encoding.ASCII.GetString(bytes);
            return token is not null;
        }
    }

    /// <summary>Compares a presented token in fixed time; an empty or absent token, or any token while off, never
    /// matches.</summary>
    /// <param name="presented">The token text from an Authorization header or the access form.</param>
    /// <returns><see langword="true"/> when it equals the current token.</returns>
    /// <remarks>Timing: the length is no secret (always 43), so a length mismatch may return early; equal lengths
    /// compare in fixed time.</remarks>
    public bool Matches(ReadOnlySpan<char> presented)
    {
        if (presented.IsEmpty || presented.Length > _MaxPresented)
        {
            return false;
        }

        Span<byte> utf8 = stackalloc byte[_MaxPresented * 3];
        int written = Encoding.UTF8.GetBytes(presented, utf8);
        lock (_Change)
        {
            byte[]? token = _Token;
            return token is not null && written == token.Length
                && CryptographicOperations.FixedTimeEquals(utf8[..written], token);
        }
    }

    #endregion
}
