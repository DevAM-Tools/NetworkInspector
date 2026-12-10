// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources;

/// <summary>
/// Sanitizes untrusted interface names and descriptions parsed from capture files so control characters,
/// line/paragraph separators, and Unicode bidirectional override characters cannot break registry validation
/// or spoof terminal/UI rendering.
/// </summary>
/// <remarks>Stateless; all members are thread-safe.</remarks>
internal static class InterfaceTextSanitizer
{
    #region Internal API

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="c"/> is a Unicode line/paragraph separator or bidirectional
    /// control character that must never appear in display names or descriptions.
    /// </summary>
    internal static bool IsUnsafeFormatChar(char c) =>
        c is '\u2028' or '\u2029' or '\u061C' or '\u200E' or '\u200F'
            || (c >= '\u202A' && c <= '\u202E')
            || (c >= '\u2066' && c <= '\u2069');

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="name"/> is a safe non-empty UI name accepted by
    /// <see cref="NameValidation.IsValidUiName"/> and free of bidirectional/line-separator spoofing characters.
    /// </summary>
    internal static bool IsSafeUiName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !NameValidation.IsValidUiName(name))
        {
            return false;
        }

        for (int i = 0; i < name.Length; i++)
        {
            if (IsUnsafeFormatChar(name[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns a description guaranteed to satisfy <see cref="NameValidation.IsValidDescription"/> and free of
    /// bidirectional or Unicode line/paragraph separator controls, or <see langword="null"/> when the input is
    /// <see langword="null"/> or contains no valid text.
    /// </summary>
    internal static string? SanitizeDescription(string? description)
    {
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        bool needsClean = false;
        for (int i = 0; i < description.Length; i++)
        {
            char c = description[i];
            if ((char.IsControl(c) && c != '\n' && c != '\r') || IsUnsafeFormatChar(c))
            {
                needsClean = true;
                break;
            }
        }

        if (!needsClean)
        {
            return description;
        }

        char[] buffer = new char[description.Length];
        int written = 0;
        for (int i = 0; i < description.Length; i++)
        {
            char c = description[i];
            if ((char.IsControl(c) && c != '\n' && c != '\r') || IsUnsafeFormatChar(c))
            {
                continue;
            }

            buffer[written++] = c;
        }

        return written == 0
            ? null
            : new string(buffer, 0, written);
    }

    #endregion
}
