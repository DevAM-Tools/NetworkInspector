// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>
/// The rules every license entry must hold, checked when an inventory is built or read, plus Unicode scalar ordering
/// and untrusted diagnostic sanitization. Stateless; thread-safe.
/// </summary>
/// <remarks>
/// The bounds are format rules of the inventory, not limits: a display field thousands of times longer than a line is a
/// damaged file (FACT), so no user setting changes them. The size of a whole inventory is bounded by the caller's
/// <c>maxBytes</c> (<see cref="LicenseInventory.TryRead"/>). Sync: the parameter docs of <see cref="LicenseEntry"/>.
/// </remarks>
internal static class LicenseEntryRules
{
    /// <summary>The longest name and required-by in Unicode scalar values.</summary>
    private const int _MaxName = 256;

    /// <summary>The longest version in Unicode scalar values.</summary>
    private const int _MaxVersion = 128;

    /// <summary>The longest license expression and holder line in Unicode scalar values.</summary>
    private const int _MaxLine = 1024;

    /// <summary>The longest link in Unicode scalar values.</summary>
    private const int _MaxLink = 2048;

    /// <summary>The Unicode replacement character used to neutralize unsafe diagnostic characters.</summary>
    private const char _Replacement = '\uFFFD';

    /// <summary>Checks one entry, in the order of its members.</summary>
    /// <param name="entry">The entry; not <see langword="null"/>.</param>
    /// <param name="problem">The first broken rule, one English sentence, when the method returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every rule holds.</returns>
    /// <remarks>Lengths are Unicode scalar values (<see cref="Rune"/>). A null member of a non-nullable fact (possible
    /// from a caller that ignores the annotations) counts as empty.</remarks>
    internal static bool TryValidate(LicenseEntry entry, [NotNullWhen(false)] out string? problem)
    {
        problem = _FirstProblem(entry);
        return problem is null;
    }

    /// <summary>Compares two strings in Unicode scalar value order (identical to UTF-8 byte order);
    /// <see langword="null"/> sorts before every non-null string.</summary>
    /// <param name="left">The first string, or <see langword="null"/>.</param>
    /// <param name="right">The second string, or <see langword="null"/>.</param>
    /// <returns>Negative, zero, or positive.</returns>
    /// <remarks>UTF-16 ordinal comparison orders supplementary-plane scalars (<c>U+10000</c>–<c>U+10FFFF</c>) before
    /// <c>U+E000</c>–<c>U+FFFF</c>. Comparing decoded scalar values gives canonical UTF-8 order with zero
    /// allocations.</remarks>
    internal static int CompareUtf8Ordinal(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        int sharedLength = Math.Min(left.Length, right.Length);
        int index = 0;
        while (index < sharedLength && left[index] == right[index])
        {
            index++;
        }

        if (index == sharedLength)
        {
            return left.Length.CompareTo(right.Length);
        }

        char leftChar = left[index];
        char rightChar = right[index];
        if (leftChar < 0xD800 && rightChar < 0xD800)
        {
            return leftChar - rightChar;
        }

        // If the shared preceding code unit was a high surrogate, a paired supplementary scalar (>= 0x10000) always
        // sorts after an unpaired high surrogate (0xD800..0xDBFF), even when the other string starts a fresh surrogate
        // pair at index.
        if (index > 0 && char.IsHighSurrogate(left[index - 1]))
        {
            bool leftPaired = char.IsLowSurrogate(leftChar);
            bool rightPaired = char.IsLowSurrogate(rightChar);
            if (leftPaired != rightPaired)
            {
                return leftPaired
                    ? 1
                    : -1;
            }
        }

        int leftScalar = _ScalarAt(left, index);
        int rightScalar = _ScalarAt(right, index);
        return leftScalar.CompareTo(rightScalar);
    }

    /// <summary>Neutralizes control, line-separator, bidirectional control, and unpaired surrogate characters in an
    /// untrusted diagnostic detail and caps its total length to at most <paramref name="maxScalars"/> Unicode scalar
    /// values (including <c>…</c> when truncated).</summary>
    /// <param name="detail">The untrusted text.</param>
    /// <param name="maxScalars">The maximum total scalar values in the returned string.</param>
    /// <returns>The sanitized single-line diagnostic text.</returns>
    internal static string SanitizeDetail(string detail, int maxScalars)
    {
        int limit = Math.Max(1, maxScalars);
        StringBuilder builder = new(Math.Min(detail.Length, limit));
        ReadOnlySpan<char> remaining = detail;
        int written = 0;
        int lastStart = 0;
        while (!remaining.IsEmpty)
        {
            if (written == limit)
            {
                builder.Length = lastStart;
                _ = builder.Append('…');
                break;
            }

            lastStart = builder.Length;
            OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune, out int consumed);
            if (status != OperationStatus.Done)
            {
                _ = builder.Append(_Replacement);
                remaining = remaining[Math.Max(1, consumed)..];
                written++;
                continue;
            }

            if (_IsDisallowedSingleLineRune(rune))
            {
                _ = builder.Append(_Replacement);
            }
            else
            {
                _ = builder.Append(remaining[..consumed]);
            }

            remaining = remaining[consumed..];
            written++;
        }

        return builder.ToString();
    }

    /// <summary>The first broken rule of an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The problem text, or <see langword="null"/> when every rule holds.</returns>
    private static string? _FirstProblem(LicenseEntry entry)
    {
        if (!Enum.IsDefined(entry.Kind))
        {
            return "kind is not a known entry kind.";
        }

        if (_ValidateSingleLine(entry.Name, _MaxName, "name") is { } nameProblem)
        {
            return nameProblem;
        }

        if (_ValidateSingleLine(entry.Version, _MaxVersion, "version") is { } versionProblem)
        {
            return versionProblem;
        }

        if (_ValidateSingleLine(entry.License, _MaxLine, "license") is { } licenseProblem)
        {
            return licenseProblem;
        }

        if (_ValidateSingleLine(entry.Holder, _MaxLine, "holder") is { } holderProblem)
        {
            return holderProblem;
        }

        if (_ValidateText(entry.Text) is { } textProblem)
        {
            return textProblem;
        }

        if (entry.Link is not null && !_IsWebLink(entry.Link))
        {
            return "link must be an absolute http or https address of at most 2048 characters.";
        }

        if (entry.RequiredBy is not null
            && _ValidateSingleLine(entry.RequiredBy, _MaxName, "requiredBy") is { } requiredByProblem)
        {
            return requiredByProblem;
        }

        return null;
    }

    /// <summary>Validates a required single-line fact: 1 to <paramref name="maximum"/> scalar values, not whitespace
    /// only, and free of control, line-separator, bidirectional control, and unpaired surrogate characters.</summary>
    /// <param name="value">The value; <see langword="null"/> fails.</param>
    /// <param name="maximum">The maximum Unicode scalar count.</param>
    /// <param name="field">The field name for the problem text.</param>
    /// <returns>The problem text, or <see langword="null"/> when valid.</returns>
    private static string? _ValidateSingleLine(string? value, int maximum, string field)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{field} must have 1 to {maximum} characters.");
        }

        ReadOnlySpan<char> remaining = value;
        int scalars = 0;
        bool hasVisible = false;
        while (!remaining.IsEmpty)
        {
            OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune, out int consumed);
            if (status != OperationStatus.Done)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{field} must not contain unpaired surrogates.");
            }

            scalars++;
            if (scalars > maximum)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{field} must have 1 to {maximum} characters.");
            }

            if (_IsDisallowedSingleLineRune(rune))
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{field} must not contain control or bidirectional characters.");
            }

            if (!Rune.IsWhiteSpace(rune))
            {
                hasVisible = true;
            }

            remaining = remaining[consumed..];
        }

        return hasVisible
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{field} must not be whitespace only.");
    }

    /// <summary>Validates a full license text: non-empty, not whitespace only, and free of control characters other
    /// than CR/LF/TAB, bidirectional controls, and unpaired surrogates.</summary>
    /// <param name="text">The license text; <see langword="null"/> fails.</param>
    /// <returns>The problem text, or <see langword="null"/> when valid.</returns>
    private static string? _ValidateText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "text must not be empty.";
        }

        ReadOnlySpan<char> remaining = text;
        bool hasVisible = false;
        while (!remaining.IsEmpty)
        {
            OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune, out int consumed);
            if (status != OperationStatus.Done)
            {
                return "text must not contain unpaired surrogates.";
            }

            if (_IsDisallowedTextRune(rune))
            {
                return "text must not contain disallowed control or bidirectional characters.";
            }

            if (!Rune.IsWhiteSpace(rune))
            {
                hasVisible = true;
            }

            remaining = remaining[consumed..];
        }

        return hasVisible
            ? null
            : "text must not be whitespace only.";
    }

    /// <summary>Whether a link is an absolute http or https address of at most 2,048 scalar values, with a non-empty
    /// host, no userinfo, and no whitespace, control, or bidirectional characters.</summary>
    /// <param name="link">The link.</param>
    /// <returns><see langword="true"/> for a valid web link.</returns>
    /// <remarks>Security: a link is shown to people and may be opened; other schemes (file, javascript, data), embedded
    /// credentials, and terminal/bidi injection characters are refused.</remarks>
    private static bool _IsWebLink(string link)
    {
        if (_ValidateSingleLine(link, _MaxLink, "link") is not null)
        {
            return false;
        }

        foreach (Rune rune in link.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                return false;
            }
        }

        if (!Uri.TryCreate(link, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        if (string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        int schemeEnd = link.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0)
        {
            return false;
        }

        ReadOnlySpan<char> afterScheme = link.AsSpan(schemeEnd + 3);
        int authorityEnd = afterScheme.IndexOfAny('/', '?', '#');
        ReadOnlySpan<char> authority = authorityEnd < 0
            ? afterScheme
            : afterScheme[..authorityEnd];
        return !authority.IsEmpty && !authority.Contains('@');
    }

    /// <summary>Whether a scalar value is disallowed in a single-line field.</summary>
    /// <param name="rune">The scalar value.</param>
    /// <returns><see langword="true"/> when the scalar is a control, line/paragraph separator, or bidi
    /// control.</returns>
    private static bool _IsDisallowedSingleLineRune(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control
        || rune.Value is 0x2028 or 0x2029
        || _IsBidiControl(rune.Value);

    /// <summary>Whether a scalar value is disallowed in multi-line license text.</summary>
    /// <param name="rune">The scalar value.</param>
    /// <returns><see langword="true"/> when the scalar is a bidi control or a control character other than CR, LF,
    /// or TAB.</returns>
    private static bool _IsDisallowedTextRune(Rune rune) =>
        _IsBidiControl(rune.Value)
        || (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control
            && rune.Value is not ('\r' or '\n' or '\t'));

    /// <summary>Whether a scalar value is a Unicode bidirectional override or isolate control.</summary>
    /// <param name="value">The Unicode scalar value.</param>
    /// <returns><see langword="true"/> for <c>U+202A</c>–<c>U+202E</c> and <c>U+2066</c>–<c>U+2069</c>.</returns>
    private static bool _IsBidiControl(int value) =>
        value is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);

    /// <summary>Decodes the scalar value at <paramref name="index"/>, stepping back one code unit when
    /// <paramref name="index"/> points to the low surrogate of a surrogate pair.</summary>
    /// <param name="text">The string.</param>
    /// <param name="index">The first differing UTF-16 index.</param>
    /// <returns>The Unicode scalar value, or the UTF-16 code unit for an unpaired surrogate.</returns>
    private static int _ScalarAt(string text, int index)
    {
        if (char.IsLowSurrogate(text[index]) && index > 0 && char.IsHighSurrogate(text[index - 1]))
        {
            return char.ConvertToUtf32(text[index - 1], text[index]);
        }

        if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            return char.ConvertToUtf32(text[index], text[index + 1]);
        }

        return text[index];
    }
}
