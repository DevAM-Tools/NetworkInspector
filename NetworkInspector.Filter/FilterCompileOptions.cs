// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter;

#region Callback surface

/// <summary>Classifies a name span reported by <see cref="FilterFieldNameSpanCallback"/>.</summary>
public enum FilterFieldNameKind : byte
{
    /// <summary>A dotted field path such as <c>udp.port</c>.</summary>
    FieldPath = 0,

    /// <summary>A bare name used as a protocol/presence test such as <c>tcp</c>.</summary>
    ProtocolName = 1,

    /// <summary>A scope anchor name following <c>$</c>.</summary>
    ScopeAnchor = 2,

    /// <summary>
    /// A trailing name the parser could not complete, for example the <c>tcp.por</c> prefix in
    /// <c>"tcp.por == "</c>. Reported so a UI can offer completions mid-edit.
    /// </summary>
    Incomplete = 3,
}

/// <summary>
/// Receives every field, protocol and scope-anchor name span found while lexing and parsing.
/// <para>
/// The callback fires even when compilation ultimately fails, so an editor can offer
/// completions for partially typed expressions. Implementations must not throw; an exception
/// is converted into <see cref="FilterErrorKind.CallbackFailed"/> and aborts the compile.
/// </para>
/// </summary>
/// <param name="expression">The full expression being parsed.</param>
/// <param name="startInclusive">Start offset of the name.</param>
/// <param name="length">Length of the name.</param>
/// <param name="kind">How the parser interpreted the name.</param>
public delegate void FilterFieldNameSpanCallback(
    ReadOnlySpan<char> expression,
    int startInclusive,
    int length,
    FilterFieldNameKind kind);

#endregion

#region Options

/// <summary>
/// Optional inputs for <see cref="Filter.Compile(string, IStack, FilterCompileOptions?)"/> and
/// <see cref="Filter.TryParse(string, FilterCompileOptions?, out FilterError?)"/>.
/// </summary>
public sealed class FilterCompileOptions
{
    #region Properties

    /// <summary>
    /// Optional name-span sink used by editors; see <see cref="FilterFieldNameSpanCallback"/>. For completion
    /// lists at a caret position use <see cref="Filter.GetCompletions"/>.
    /// </summary>
    public FilterFieldNameSpanCallback? OnFieldNameSpan
    {
        get; init;
    }

    /// <summary>
    /// Overrides the <c>filter.regexTimeout</c> profile setting for the <c>matches</c> operator. The catalog default is
    /// one second.
    /// <para>
    /// Allowed range: greater than zero and at most <c>int.MaxValue - 1</c> milliseconds (the limit of
    /// <see cref="Regex"/>), or <see cref="Regex.InfiniteMatchTimeout"/> to remove the bound. A value outside the range
    /// makes <see cref="Filter.Compile(string, IStack, FilterCompileOptions?)"/> and
    /// <see cref="Filter.TryParse(string, FilterCompileOptions?, out FilterError?)"/> fail with
    /// <see cref="FilterErrorKind.InvalidValue"/> and a message that names the range.
    /// </para>
    /// <para>
    /// Patterns run on the linear-time <see cref="RegexOptions.NonBacktracking"/> engine whenever it supports
    /// them; such patterns cannot time out. The timeout bounds only patterns that need backtracking
    /// (lookaround, backreferences, atomic groups). The pattern is compiled once at parse time, so a filter
    /// derived with <see cref="Filter.TryDerive(IStack, out Filter?, out FilterError?)"/> keeps this timeout.
    /// </para>
    /// </summary>
    public TimeSpan? RegexTimeout
    {
        get; init;
    }

    /// <summary>
    /// Whether <see cref="Filter.TryIsMatch"/> stores each packet verdict in the match cache.
    /// Defaults to <see langword="true"/> (needed for Sessions re-query and stateful re-reads).
    /// Set <see langword="false"/> for forward-only convert/export so the cache does not grow
    /// with every evaluated packet id. Ignored (always on) for stateful programs: <c>flank(…)</c> needs the
    /// cache so that re-querying a packet never feeds its sample to the tracker twice.
    /// </summary>
    public bool EnableMatchCache
    {
        get; init;
    } = true;

    /// <summary>
    /// Optional code-generation backend. Leaving this unset uses
    /// <see cref="EvalTreeCodegen"/>. The property is internal because
    /// <see cref="IFilterCodegen"/> is an implementation seam rather than public API.
    /// </summary>
    internal IFilterCodegen? Codegen
    {
        get; init;
    }

    #endregion
}

#endregion
