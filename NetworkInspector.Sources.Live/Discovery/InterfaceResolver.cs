// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Discovery;

/// <summary>Distinguishes a single matched <see cref="LiveInterfaceInfo"/> from multi-interface <c>any</c>
/// capture.</summary>
internal enum InterfaceResolutionKind : byte
{
    /// <summary>Selector matched one concrete <see cref="LiveInterfaceInfo"/> entry.</summary>
    Single = 0,

    /// <summary>Selector requested multi-interface capture across all available operational or loopback local
    /// interfaces.</summary>
    Any = 1,
}

/// <summary>
/// Resolves user or CLI interface selectors deterministically against discovered <see cref="LiveInterfaceInfo"/>
/// entries. Stateless; thread-safe.
/// </summary>
internal static class InterfaceResolver
{
    #region Selector resolution

    /// <summary>Finds the single <see cref="LiveInterfaceInfo"/> matching <paramref name="selector"/>.</summary>
    /// <param name="selector">Exact OS device name, Windows GUID (with or without braces), CLI selector, or friendly
    /// <c>UiName</c>.</param>
    /// <param name="interfaces">Discovered local capture interfaces.</param>
    /// <param name="match">Resolved interface when returning <see langword="true"/>.</param>
    /// <param name="error">Structured error (<c>InvalidOption</c>, <c>AmbiguousInterface</c>, or
    /// <c>InterfaceNotFound</c>) on failure.</param>
    /// <returns><see langword="true"/> when exactly one single interface matched; <see langword="false"/>
    /// otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="interfaces"/> is <see langword="null"/>.</exception>
    internal static bool TryResolve(
        string selector,
        IReadOnlyList<LiveInterfaceInfo> interfaces,
        [NotNullWhen(true)] out LiveInterfaceInfo? match,
        [NotNullWhen(false)] out LiveCaptureError? error)
    {
        if (!TryResolveSelector(selector, interfaces, out InterfaceResolutionKind kind,
            out LiveInterfaceInfo? singleMatch, out error))
        {
            match = null;
            return false;
        }

        if (kind == InterfaceResolutionKind.Single)
        {
            match = singleMatch!; // Invariant: Single resolution always populates singleMatch.
            return true;
        }

        match = null;
        string trimmed = selector.Trim();
        string shown = InterfaceSanitizer.SanitizeText(trimmed)
            ?? InterfaceSanitizer.InvalidFallback;
        error = new LiveCaptureError(LiveCaptureErrorCode.InterfaceNotFound, Invariant($"Capture interface '{shown}' was not found."));
        return false;
    }

    /// <summary>
    /// Resolves <paramref name="selector"/> to either one concrete <see cref="LiveInterfaceInfo"/>
    /// (<see cref="InterfaceResolutionKind.Single"/>) or multi-interface <c>any</c> capture
    /// (<see cref="InterfaceResolutionKind.Any"/>).
    /// </summary>
    /// <param name="selector">
    /// Exact OS device name, Windows GUID (with or without braces), CLI selector, friendly <c>UiName</c>, or
    /// case-insensitive <c>any</c>.
    /// </param>
    /// <param name="interfaces">Discovered local capture interfaces.</param>
    /// <param name="kind">Resolution kind when returning <see langword="true"/>.</param>
    /// <param name="singleMatch">Matched interface when <paramref name="kind"/> is
    /// <see cref="InterfaceResolutionKind.Single"/>.</param>
    /// <param name="error">Structured error (<c>InvalidOption</c>, <c>AmbiguousInterface</c>, or
    /// <c>InterfaceNotFound</c>) on failure.</param>
    /// <returns><see langword="true"/> when <paramref name="selector"/> resolved; <see langword="false"/>
    /// otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="interfaces"/> is <see langword="null"/>.</exception>
    internal static bool TryResolveSelector(
        string selector,
        IReadOnlyList<LiveInterfaceInfo> interfaces,
        out InterfaceResolutionKind kind,
        out LiveInterfaceInfo? singleMatch,
        [NotNullWhen(false)] out LiveCaptureError? error)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        kind = InterfaceResolutionKind.Single;
        singleMatch = null;
        if (string.IsNullOrWhiteSpace(selector))
        {
            error = new LiveCaptureError(LiveCaptureErrorCode.InvalidOption, "Interface selector must not be empty.");
            return false;
        }

        string trimmed = selector.Trim();

        // 1. Exact OS device name (\Device\NPF_{GUID}, eth0, en0, or Linux native "any").
        StringComparison deviceComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        for (int i = 0; i < interfaces.Count; i++)
        {
            if (string.Equals(interfaces[i].DeviceName, trimmed, deviceComparison))
            {
                singleMatch = interfaces[i];
                error = null;
                return true;
            }
        }

        // 2. Windows adapter GUID with or without curly braces, plus exact CLI Selector match.
        bool isGuid = Guid.TryParse(trimmed, out Guid targetGuid);
        for (int i = 0; i < interfaces.Count; i++)
        {
            LiveInterfaceInfo candidate = interfaces[i];
            if (isGuid
                && InterfaceSanitizer.TryExtractWindowsNpcapGuid(candidate.DeviceName, out Guid candidateGuid, out _)
                && candidateGuid == targetGuid)
            {
                singleMatch = candidate;
                error = null;
                return true;
            }

            if (string.Equals(candidate.Selector, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                singleMatch = candidate;
                error = null;
                return true;
            }
        }

        // 3. Human-readable UiName: exact ordinal first, then case-insensitive; refuse ambiguity explicitly.
        if (_TryMatchByUiName(trimmed, interfaces, StringComparison.Ordinal, out singleMatch, out error))
        {
            return true;
        }

        if (error is not null)
        {
            return false;
        }

        if (_TryMatchByUiName(trimmed, interfaces, StringComparison.OrdinalIgnoreCase, out singleMatch, out error))
        {
            return true;
        }

        if (error is not null)
        {
            return false;
        }

        // 4. Case-insensitive "any" wildcard when the OS runtime did not expose a single native "any" device above.
        if (string.Equals(trimmed, "any", StringComparison.OrdinalIgnoreCase))
        {
            kind = InterfaceResolutionKind.Any;
            singleMatch = null;
            error = null;
            return true;
        }

        string shown = InterfaceSanitizer.SanitizeText(trimmed)
            ?? InterfaceSanitizer.InvalidFallback;
        error = new LiveCaptureError(LiveCaptureErrorCode.InterfaceNotFound, Invariant($"Capture interface '{shown}' was not found."));
        return false;
    }

    /// <summary>Matches <paramref name="selector"/> against <see cref="LiveInterfaceInfo.UiName"/> using
    /// <paramref name="comparison"/>.</summary>
    /// <param name="selector">Trimmed selector string.</param>
    /// <param name="interfaces">Candidate interfaces.</param>
    /// <param name="comparison">String comparison rule.</param>
    /// <param name="match">Unique matching interface when returning <see langword="true"/>.</param>
    /// <param name="error">Set to <see cref="LiveCaptureErrorCode.AmbiguousInterface"/> when two or more interfaces
    /// share the same name.</param>
    /// <returns><see langword="true"/> on a unique match; <see langword="false"/> on zero matches or
    /// ambiguity.</returns>
    private static bool _TryMatchByUiName(
        string selector,
        IReadOnlyList<LiveInterfaceInfo> interfaces,
        StringComparison comparison,
        [NotNullWhen(true)] out LiveInterfaceInfo? match,
        out LiveCaptureError? error)
    {
        match = null;
        error = null;
        List<LiveInterfaceInfo>? hits = null;
        for (int i = 0; i < interfaces.Count; i++)
        {
            if (string.Equals(interfaces[i].UiName, selector, comparison))
            {
                if (match is null && hits is null)
                {
                    match = interfaces[i];
                }
                else
                {
                    hits ??= [match!]; // Invariant: match was set on the first hit above.
                    match = null;
                    hits.Add(interfaces[i]);
                }
            }
        }

        if (hits is not null)
        {
            string shown = InterfaceSanitizer.SanitizeText(selector)
                ?? InterfaceSanitizer.InvalidFallback;
            string candidates = string.Join(", ", hits.ConvertAll(static item => item.Selector));
            error = new LiveCaptureError(
                LiveCaptureErrorCode.AmbiguousInterface,
                Invariant($"Interface name '{shown}' is ambiguous; matching selectors: {candidates}."));
            return false;
        }

        return match is not null;
    }

    #endregion
}
