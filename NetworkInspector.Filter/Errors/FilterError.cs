// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Errors;

/// <summary>
/// Describes a filter compilation or evaluation failure together with the source position it
/// applies to.
/// <para>
/// Filter errors are values, never exceptions: every public filter API reports failures through
/// <see cref="FilterResult{T}"/> or a <c>Try*</c> pattern so the hot path stays exception-free.
/// </para>
/// <para><b>Thread-safety:</b> immutable after construction; safe to share across threads.</para>
/// </summary>
public sealed class FilterError
{
    #region Construction

    /// <summary>
    /// Creates a filter error with optional position information. Arguments are not validated (omitted on purpose):
    /// the constructor is private and only the factories below call it with their own message text; position and length
    /// are -1 when no source span applies.
    /// </summary>
    private FilterError(FilterErrorKind kind, string message, int position, int length, string? suggestion = null)
    {
        Kind = kind;
        Message = message;
        Position = position;
        Length = length;
        Suggestion = suggestion;
    }

    #endregion

    #region Properties

    /// <summary>The error category.</summary>
    public FilterErrorKind Kind { get; }

    /// <summary>Human-readable error description.</summary>
    public string Message { get; }

    /// <summary>Character offset into the filter expression, or -1 when unknown.</summary>
    public int Position { get; }

    /// <summary>Span length in characters, or -1 when unknown.</summary>
    public int Length { get; }

    /// <summary>Whether <see cref="Position"/> and <see cref="Length"/> carry usable values.</summary>
    public bool HasPosition => Position >= 0;

    /// <summary>
    /// A replacement for the text at <see cref="Position"/> / <see cref="Length"/> that would likely fix the
    /// error, or <see langword="null"/>. Set for <see cref="FilterErrorKind.UnknownField"/> when the stack knows
    /// a name close to the one written (for example <c>udp.srcport</c> for <c>udp.srcprot</c>), so an editor can
    /// offer a quick fix. The <see cref="Message"/> already mentions it.
    /// </summary>
    public string? Suggestion { get; }

    #endregion

    #region Quoting

    /// <summary>Maximum Unicode scalar values included when quoting untrusted expression input in error
    /// messages.</summary>
    private const int _MaxQuoteLength = 32;

    /// <summary>
    /// Formats untrusted expression text for inclusion in a single-line error message: bounds the excerpt to at most
    /// 32 Unicode scalar values (appending <c>…</c> when longer, never splitting surrogate pairs) and replaces all
    /// Unicode control characters (<c>Cc</c>), line/paragraph separators (<c>U+2028</c>/<c>U+2029</c>), bidirectional
    /// formatting controls (<c>U+202A</c>–<c>U+202E</c>, <c>U+2066</c>–<c>U+2069</c>), and unpaired surrogates with
    /// <c>U+FFFD</c>.
    /// </summary>
    /// <param name="text">Untrusted source text or token excerpt.</param>
    /// <returns>Sanitized single-line excerpt safe for logs, terminals, and UI messages.</returns>
    /// <remarks>
    /// Security: untrusted filter expressions reach terminals and logs through error messages. Threat: log forging,
    /// terminal control injection, bidi spoofing, and unbounded error-message amplification. Mitigation: 32-Rune cap
    /// and <c>U+FFFD</c> replacement. Rejected: quoting raw source text. Residual risk: shortened diagnostic quote.
    /// Sync: NetworkInspector.Values/InputQuote.cs Of (same rule).
    /// </remarks>
    internal static string Quote(ReadOnlySpan<char> text)
    {
        Span<char> buffer = stackalloc char[(_MaxQuoteLength * 2) + 1];
        int written = 0;
        int count = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (count == _MaxQuoteLength)
            {
                buffer[written++] = '…';
                break;
            }

            Rune output = _IsUnsafeRune(rune)
                ? Rune.ReplacementChar
                : rune;
            written += output.EncodeToUtf16(buffer[written..]);
            count++;
        }

        return new string(buffer[..written]);
    }

    /// <summary>Whether <paramref name="rune"/> must be replaced with <c>U+FFFD</c> in quoted error
    /// excerpts.</summary>
    /// <param name="rune">Unicode scalar value to inspect.</param>
    /// <returns><see langword="true"/> for controls, <c>U+2028</c>/<c>U+2029</c>, and bidi controls.</returns>
    private static bool _IsUnsafeRune(Rune rune)
    {
        int value = rune.Value;
        return Rune.IsControl(rune)
            || value is 0x2028 or 0x2029
            || (value >= 0x202A && value <= 0x202E)
            || (value >= 0x2066 && value <= 0x2069);
    }

    #endregion

    #region Factories

    /// <summary>Creates a lexer error at a specific position.</summary>
    public static FilterError Lexer(string message, int position, int length) =>
        new(FilterErrorKind.LexerError, message, position, length);

    /// <summary>Creates a syntax error at a specific position.</summary>
    public static FilterError Syntax(string message, int position, int length) =>
        new(FilterErrorKind.SyntaxError, message, position, length);

    /// <summary>Creates an invalid-literal error at a specific position.</summary>
    public static FilterError InvalidValue(string message, int position, int length) =>
        new(FilterErrorKind.InvalidValue, message, position, length);

    /// <summary>Creates an error for a language construct removed in v1.</summary>
    public static FilterError UnsupportedFeature(string feature, int position, int length) =>
        new(
            FilterErrorKind.UnsupportedFeature,
            Invariant($"'{Quote(feature)}' was removed from the filter language in v1"),
            position,
            length);

    /// <summary>Creates an error for a field name that is unknown on the compile-time stack.</summary>
    public static FilterError UnknownField(string name, int position, int length) =>
        UnknownField(name, position, length, suggestion: null);

    /// <summary>
    /// Creates an error for a field name that is unknown on the compile-time stack, naming the closest known
    /// name as <see cref="Suggestion"/> when there is one.
    /// </summary>
    public static FilterError UnknownField(string name, int position, int length, string? suggestion)
    {
        string safeName = Quote(name);
        return new(
            FilterErrorKind.UnknownField,
            suggestion is null
                ? Invariant($"Unknown field or protocol '{safeName}'")
                : Invariant($"Unknown field or protocol '{safeName}'. Did you mean '{suggestion}'?"),
            position,
            length,
            suggestion);
    }

    /// <summary>Creates an operand/operator mismatch error.</summary>
    public static FilterError TypeMismatch(string message, int position, int length) =>
        new(FilterErrorKind.TypeMismatch, message, position, length);

    /// <summary>Creates the error returned when a non-empty expression is compiled without a stack.</summary>
    public static FilterError StackRequired() =>
        new(
            FilterErrorKind.StackRequired,
            "A non-empty filter expression requires a protocol stack. Use Filter.Compile(expression, stack).",
            -1,
            -1);

    /// <summary>Creates an internal code-generation error.</summary>
    public static FilterError Compiler(string message) =>
        new(FilterErrorKind.CompilerError, message, -1, -1);

    /// <summary>Creates the error raised when a user-supplied compile callback throws.</summary>
    public static FilterError CallbackFailed(string message) =>
        new(FilterErrorKind.CallbackFailed, Invariant($"Filter compile callback threw: {message}"), -1, -1);

    /// <summary>Creates a packet-evaluation error.</summary>
    public static FilterError Runtime(string message) =>
        new(FilterErrorKind.RuntimeError, message, -1, -1);

    /// <summary>Creates the error raised when a stateful filter is queried out of ascending packet order.</summary>
    public static FilterError OutOfOrder(int packetId, int highestEvaluatedId) =>
        new(
            FilterErrorKind.OutOfOrder,
            Invariant($"Stateful filter requires ascending packet order: packet {packetId} follows {highestEvaluatedId}. ") +
            "Call ResetState() before replaying earlier packets.",
            -1,
            -1);

    /// <summary>Creates the error raised when a skip-tree packet is evaluated.</summary>
    public static FilterError NoFieldTree() =>
        new(
            FilterErrorKind.NoFieldTree,
            "Filter evaluation requires a packet parsed with FieldTreeMode.Build.",
            -1,
            -1);

    /// <summary>Creates the error raised when an observer compile sees a subtree scope.</summary>
    public static FilterError NeedsFieldTree() =>
        new(
            FilterErrorKind.NeedsFieldTree,
            "This expression selects a subtree and needs a field tree.",
            -1,
            -1);

    #endregion

    #region Formatting

    /// <inheritdoc />
    public override string ToString()
    {
        if (HasPosition)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"[{Kind}] at {Position} (length {Length}): {Message}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"[{Kind}]: {Message}");
    }

    #endregion
}
