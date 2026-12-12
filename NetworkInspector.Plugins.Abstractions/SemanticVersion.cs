// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Abstractions;

/// <summary>
/// A semantic version (SemVer 2.0.0): <c>major.minor.patch</c> with an optional pre-release (<c>-beta.1</c>); build
/// metadata (<c>+abc</c>) is accepted by <see cref="TryParse"/> and dropped, because it never takes part in precedence.
/// Ordering follows SemVer 2.0.0 § 11: numbers compare numerically (<c>1.10.0</c> is newer than <c>1.9.0</c>), a
/// pre-release ranks below its release, pre-release identifiers compare field by field (numeric below alphanumeric,
/// numeric numerically, alphanumeric ordinal, a shorter list below a longer one with the same start). Immutable value;
/// thread-safe. The default value is <c>0.0.0</c>.
/// </summary>
public readonly record struct SemanticVersion : IComparable<SemanticVersion>
{
    #region Construction

    /// <summary>The longest text <see cref="TryParse"/> accepts: a format rule, so a hostile attribute cannot make a
    /// parse cost more.</summary>
    public const int MaxTextLength = 256;

    /// <summary>The pre-release text; <see langword="null"/> for a release, never empty: the synthesized equality
    /// compares this
    /// field, and the default struct holds <see langword="null"/>.</summary>
    private readonly string? _PreRelease;

    /// <summary>Creates a version.</summary>
    /// <param name="major">Major number, not negative.</param>
    /// <param name="minor">Minor number, not negative.</param>
    /// <param name="patch">Patch number, not negative.</param>
    /// <param name="preRelease">Dot-separated pre-release identifiers (<c>beta.1</c>), or empty for a release.</param>
    /// <exception cref="ArgumentOutOfRangeException">A number is negative, or the canonical text exceeds
    /// <see cref="MaxTextLength"/> characters.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="preRelease"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="preRelease"/> is not a valid identifier list (empty
    /// identifier,
    /// character outside <c>[0-9A-Za-z-]</c>, numeric identifier with a leading zero).</exception>
    public SemanticVersion(int major, int minor, int patch, string preRelease = "")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(major);
        ArgumentOutOfRangeException.ThrowIfNegative(minor);
        ArgumentOutOfRangeException.ThrowIfNegative(patch);
        ArgumentNullException.ThrowIfNull(preRelease);
        if (preRelease.Length != 0)
        {
            Span<char> core = stackalloc char[32];
            _ = major.TryFormat(core, out int mLen, provider: CultureInfo.InvariantCulture);
            _ = minor.TryFormat(core, out int nLen, provider: CultureInfo.InvariantCulture);
            _ = patch.TryFormat(core, out int pLen, provider: CultureInfo.InvariantCulture);
            int coreLength = mLen + 1 + nLen + 1 + pLen;
            if (preRelease.Length > MaxTextLength - coreLength - 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(preRelease),
                    preRelease.Length,
                    Invariant($"The canonical version text must not exceed {MaxTextLength} characters."));
            }

            if (!_IsIdentifierList(preRelease, numericWithoutLeadingZero: true))
            {
                throw new ArgumentException("The pre-release is not a list of dot-separated identifiers.", nameof(preRelease));
            }
        }

        Major = major;
        Minor = minor;
        Patch = patch;
        _PreRelease = preRelease.Length == 0
            ? null
            : preRelease;
    }

    /// <summary>The major number.</summary>
    public int Major { get; }

    /// <summary>The minor number.</summary>
    public int Minor { get; }

    /// <summary>The patch number.</summary>
    public int Patch { get; }

    /// <summary>The pre-release identifiers without the leading dash; empty for a release.</summary>
    public string PreRelease => _PreRelease
        ?? string.Empty;

    #endregion

    #region Parsing

    /// <summary>
    /// Parses strict SemVer text: three numeric parts without leading zeros (so <c>1.0</c> and <c>01.2.3</c> fail), an
    /// optional <c>-pre.release</c>, an optional <c>+build.metadata</c> that is validated and dropped.
    /// </summary>
    /// <param name="text">The text; <see langword="null"/>, empty, or longer than <see cref="MaxTextLength"/>
    /// fails.</param>
    /// <param name="version">The parsed version; <see langword="default"/> when this returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a semantic version.</returns>
    /// <remarks>
    /// Security: the text comes from an untrusted file (a plugin's informational version or host requirement). The
    /// length cap
    /// bounds the work; there is no regular expression and no allocation before the text is valid; the identifier
    /// checks
    /// reject every character a log or a table could misread. Rejected: <see cref="Version"/> (four parts, no
    /// pre-release,
    /// accepts <c>1.0</c>) and a SemVer package (a new dependency for 150 lines).
    /// </remarks>
    public static bool TryParse([NotNullWhen(true)] string? text, out SemanticVersion version)
    {
        version = default;
        if (string.IsNullOrEmpty(text) || text.Length > MaxTextLength)
        {
            return false;
        }

        // 1. Build metadata: validated (leading zeros are allowed there) and dropped.
        ReadOnlySpan<char> rest = text;
        int plus = rest.IndexOf('+');
        if (plus >= 0)
        {
            if (!_IsIdentifierList(rest[(plus + 1)..], numericWithoutLeadingZero: false))
            {
                return false;
            }

            rest = rest[..plus];
        }

        // 2. Pre-release: after the first dash (the numeric core holds no dash).
        int dash = rest.IndexOf('-');
        ReadOnlySpan<char> core = dash >= 0
            ? rest[..dash]
            : rest;
        if (dash >= 0 && !_IsIdentifierList(rest[(dash + 1)..], numericWithoutLeadingZero: true))
        {
            return false;
        }

        // 3. Exactly three numeric parts.
        int firstDot = core.IndexOf('.');
        if (firstDot <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> afterFirst = core[(firstDot + 1)..];
        int secondDot = afterFirst.IndexOf('.');
        if (secondDot <= 0
            || !_TryNumber(core[..firstDot], out int major)
            || !_TryNumber(afterFirst[..secondDot], out int minor)
            || !_TryNumber(afterFirst[(secondDot + 1)..], out int patch))
        {
            return false;
        }

        string preRelease = dash >= 0
            ? rest[(dash + 1)..].ToString()
            : string.Empty;
        version = new SemanticVersion(major, minor, patch, preRelease);
        return true;
    }

    #endregion

    #region Precedence

    /// <summary>Compares by SemVer 2.0.0 precedence; allocates nothing.</summary>
    /// <param name="other">The version to compare with.</param>
    /// <returns>Negative when this is older, zero when equal in precedence, positive when newer.</returns>
    public int CompareTo(SemanticVersion other)
    {
        int result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }

        if (result == 0)
        {
            result = Patch.CompareTo(other.Patch);
        }

        return result != 0
            ? result
            : _ComparePreRelease(PreRelease, other.PreRelease);
    }

    /// <summary>Whether <paramref name="left"/> is older than <paramref name="right"/>.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> ranks below <paramref name="right"/>.</returns>
    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

    /// <summary>Whether <paramref name="left"/> is newer than <paramref name="right"/>.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> ranks above <paramref name="right"/>.</returns>
    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

    /// <summary>Whether <paramref name="left"/> is not newer than <paramref name="right"/>.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> ranks below or equal.</returns>
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

    /// <summary>Whether <paramref name="left"/> is not older than <paramref name="right"/>.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> ranks above or equal.</returns>
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

    /// <summary>The canonical text <c>major.minor.patch</c> or <c>major.minor.patch-pre.release</c> (no build
    /// metadata).</summary>
    /// <returns>The text; parses back to an equal value.</returns>
    public override string ToString() => _PreRelease is null
        ? Invariant($"{Major}.{Minor}.{Patch}")
        : Invariant($"{Major}.{Minor}.{Patch}-{_PreRelease}");

    /// <summary>SemVer § 11.3 and § 11.4 on two pre-release texts; a release (empty) ranks above any
    /// pre-release.</summary>
    /// <param name="left">The first pre-release; empty for a release.</param>
    /// <param name="right">The second pre-release; empty for a release.</param>
    /// <returns>Negative, zero, or positive.</returns>
    private static int _ComparePreRelease(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        if (left.IsEmpty || right.IsEmpty)
        {
            // Both empty: equal; one empty: the release is newer.
            return _CompareRelease(left.IsEmpty, right.IsEmpty);
        }

        while (true)
        {
            int leftEnd = left.IndexOf('.');
            int rightEnd = right.IndexOf('.');
            ReadOnlySpan<char> leftId = leftEnd < 0
                ? left
                : left[..leftEnd];
            ReadOnlySpan<char> rightId = rightEnd < 0
                ? right
                : right[..rightEnd];
            int result = _CompareIdentifier(leftId, rightId);
            if (result != 0)
            {
                return result;
            }

            // Equal so far: the list that ends first is the older one.
            if (leftEnd < 0 || rightEnd < 0)
            {
                return _CompareRelease(rightEnd < 0, leftEnd < 0);
            }

            left = left[(leftEnd + 1)..];
            right = right[(rightEnd + 1)..];
        }
    }

    /// <summary>Orders two "ended" flags: both ended or both not → 0; only the first ended → positive; only the second
    /// → negative.</summary>
    /// <param name="leftEnded">Whether the first side has ended (or is a release).</param>
    /// <param name="rightEnded">Whether the second side has ended (or is a release).</param>
    /// <returns>Negative, zero, or positive.</returns>
    private static int _CompareRelease(bool leftEnded, bool rightEnded) => leftEnded.CompareTo(rightEnded);

    /// <summary>One identifier pair: numeric below alphanumeric; numeric by length then ordinal (no leading zeros, no
    /// overflow); else ordinal.</summary>
    /// <param name="left">The first identifier.</param>
    /// <param name="right">The second identifier.</param>
    /// <returns>Negative, zero, or positive.</returns>
    private static int _CompareIdentifier(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        bool leftNumeric = _IsNumeric(left);
        bool rightNumeric = _IsNumeric(right);
        if (leftNumeric != rightNumeric)
        {
            return leftNumeric
                ? -1
                : 1;
        }

        if (leftNumeric && left.Length != right.Length)
        {
            return left.Length.CompareTo(right.Length);
        }

        return left.SequenceCompareTo(right);
    }

    #endregion

    #region Identifier rules

    /// <summary>Whether the identifier is all ASCII digits.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns><see langword="true"/> for digits only.</returns>
    private static bool _IsNumeric(ReadOnlySpan<char> identifier) => identifier.IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>A number part: ASCII digits only, no leading zero unless it is exactly <c>0</c>, fits an
    /// <see cref="int"/>.</summary>
    /// <param name="part">The part.</param>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> for a valid number part.</returns>
    private static bool _TryNumber(ReadOnlySpan<char> part, out int value)
    {
        value = 0;
        return !part.IsEmpty && _IsNumeric(part) && (part.Length == 1 || part[0] != '0')
            && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Dot-separated, non-empty identifiers of <c>[0-9A-Za-z-]</c>; optionally no leading zero in numeric
    /// ones.</summary>
    /// <param name="text">The list.</param>
    /// <param name="numericWithoutLeadingZero">Whether a numeric identifier may not start with 0 (pre-release
    /// rule).</param>
    /// <returns><see langword="true"/> for a valid list.</returns>
    private static bool _IsIdentifierList(ReadOnlySpan<char> text, bool numericWithoutLeadingZero)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        while (true)
        {
            int end = text.IndexOf('.');
            ReadOnlySpan<char> identifier = end < 0
                ? text
                : text[..end];
            if (identifier.IsEmpty || !_IsAlphanumericOrDash(identifier)
                || (numericWithoutLeadingZero && _IsNumeric(identifier) && identifier.Length > 1 && identifier[0]
                    == '0'))
            {
                return false;
            }

            if (end < 0)
            {
                return true;
            }

            text = text[(end + 1)..];
        }
    }

    /// <summary>Whether every character is an ASCII letter, digit, or dash.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool _IsAlphanumericOrDash(ReadOnlySpan<char> identifier)
    {
        foreach (char c in identifier)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '-')
            {
                return false;
            }
        }

        return true;
    }

    #endregion
}
