// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Discovery;

/// <summary>
/// Sanitizes untrusted operating-system and USB adapter names/descriptions and constructs brace-free CLI selectors.
/// Stateless; thread-safe.
/// </summary>
internal static class InterfaceSanitizer
{
    #region Constants

    /// <summary>Case-insensitive Windows Npcap device name prefix preceding the adapter GUID.</summary>
    private const string _WindowsNpfPrefix = @"\Device\NPF_";

    #endregion

    #region Sanitization and selector helpers

    /// <summary>Fallback placeholder substituted when an untrusted string consists solely of control or bidi
    /// characters.</summary>
    internal const string InvalidFallback = "<invalid>";

    /// <summary>Returns <see langword="true"/> when <paramref name="ch"/> is a Unicode control character,
    /// line/paragraph separator (<c>U+2028</c>/<c>U+2029</c>), or directional formatting control.</summary>
    /// <param name="ch">UTF-16 code unit to inspect.</param>
    /// <returns><see langword="true"/> when <paramref name="ch"/> must be replaced before display.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _IsUnsafeDisplayChar(char ch) =>
        char.IsControl(ch)
        || ch is '\u2028' or '\u2029' or '\u061C' or '\u200E' or '\u200F'
        || (ch >= '\u202A' && ch <= '\u202E')
        || (ch >= '\u2066' && ch <= '\u2069');

    /// <summary>
    /// Replaces all Unicode control characters (including CR, LF, tab, ANSI ESC), <c>U+2028</c>/<c>U+2029</c>, and
    /// directional formatting controls with single spaces so untrusted driver metadata stays single-line and satisfies
    /// <see cref="NameValidation.IsValidUiName"/>.
    /// </summary>
    /// <param name="raw">Untrusted raw text from OS or native capture metadata.</param>
    /// <returns>Sanitized single-line text, or <see langword="null"/> when empty or whitespace-only.</returns>
    internal static string? SanitizeText(string? raw)
    {
        // Security: Threat = terminal escape injection (ANSI ESC / CRLF spoofing) and bidi spoofing from hostile
        // USB/virtual adapter descriptions. Mitigation = replace every control, line/paragraph separator, and bidi
        // formatting character with a space and reject whitespace-only strings. Rejected alternative = passing raw
        // driver strings directly. Residual risk = non-control printable Unicode characters remain visible for
        // localized NIC names.
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        bool needsReplacement = false;
        for (int i = 0; i < raw.Length; i++)
        {
            if (_IsUnsafeDisplayChar(raw[i]))
            {
                needsReplacement = true;
                break;
            }
        }

        if (!needsReplacement)
        {
            string trimmedDirect = raw.Trim();
            return trimmedDirect.Length == 0
                ? null
                : trimmedDirect;
        }

        string replaced = string.Create(raw.Length, raw, static (span, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char ch = source[i];
                span[i] = _IsUnsafeDisplayChar(ch)
                    ? ' '
                    : ch;
            }
        });

        string trimmed = replaced.Trim();
        return trimmed.Length == 0
            ? null
            : trimmed;
    }

    /// <summary>
    /// Extracts the Windows adapter GUID from an Npcap device path such as <c>\Device\NPF_{GUID}</c> or a standalone
    /// braced/unbraced GUID.
    /// </summary>
    /// <param name="deviceName">Raw operating-system device name.</param>
    /// <param name="guid">Parsed <see cref="Guid"/> when returning <see langword="true"/>.</param>
    /// <param name="normalizedGuid">Uppercase brace-free <c>"D"</c>-format GUID string when returning
    /// <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a Windows NPF adapter GUID was extracted; <see langword="false"/>
    /// otherwise.</returns>
    internal static bool TryExtractWindowsNpcapGuid(string deviceName, out Guid guid, out string normalizedGuid)
    {
        guid = default;
        normalizedGuid = string.Empty;
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return false;
        }

        ReadOnlySpan<char> span = deviceName.AsSpan().Trim();
        ReadOnlySpan<char> candidate = span;

        if (span.StartsWith(_WindowsNpfPrefix, StringComparison.OrdinalIgnoreCase))
        {
            candidate = span[_WindowsNpfPrefix.Length..];
        }
        else
        {
            int braceIndex = span.IndexOf('{');
            if (braceIndex >= 0)
            {
                candidate = span[braceIndex..];
            }
        }

        if (Guid.TryParseExact(candidate, "B", out guid) || Guid.TryParseExact(candidate, "D", out guid))
        {
            normalizedGuid = guid.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Builds the shell-safe selector for <paramref name="deviceName"/>: a brace-free uppercase GUID for Windows NPF
    /// paths containing <c>{</c> or <c>}</c>, or the sanitized device name otherwise.
    /// </summary>
    /// <param name="deviceName">Raw operating-system device name.</param>
    /// <returns>Shell-safe non-empty selector string.</returns>
    internal static string BuildSelector(string deviceName)
    {
        ArgumentException.ThrowIfNullOrEmpty(deviceName);

        if ((deviceName.Contains('{') || deviceName.Contains('}'))
            && TryExtractWindowsNpcapGuid(deviceName, out _, out string normalizedGuid))
        {
            return normalizedGuid;
        }

        string? sanitized = SanitizeText(deviceName);
        return sanitized
            ?? InvalidFallback;
    }

    /// <summary>
    /// Returns a sanitized <see cref="NameValidation.IsValidInterfaceName"/>-compliant display name for
    /// <paramref name="candidate"/>, falling back to <c>"Interface {index}"</c> when blank or control-character-only.
    /// </summary>
    /// <param name="candidate">Preferred display name candidate.</param>
    /// <param name="index">Zero-based interface index used in the fallback name.</param>
    /// <returns>A guaranteed valid interface display name.</returns>
    internal static string FallbackInterfaceUiName(string? candidate, int index)
    {
        string? sanitized = SanitizeText(candidate);
        if (sanitized is not null && NameValidation.IsValidInterfaceName(sanitized))
        {
            return sanitized;
        }

        return Invariant($"Interface {index}");
    }

    #endregion
}
