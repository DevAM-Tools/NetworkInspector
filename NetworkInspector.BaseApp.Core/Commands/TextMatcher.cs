// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using Regex = System.Text.RegularExpressions.Regex;
using RegexOptions = System.Text.RegularExpressions.RegexOptions;
using RegexParseException = System.Text.RegularExpressions.RegexParseException;

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>How a filter text matches a shown text; case is ignored in every mode.</summary>
/// <remarks>Agents name a mode with the words of <see cref="TextMatcher.TryParseMode"/>: <c>contains</c>,
/// <c>startsWith</c>,
/// <c>endsWith</c>, <c>pattern</c>. Sync: the order of the names in <see cref="TextMatcher"/> (index by value).
/// </remarks>
public enum TextMatchMode
{
    /// <summary>The shown text holds the filter text anywhere, as plain characters (the default).</summary>
    Contains,

    /// <summary>The shown text begins with the filter text, as plain characters.</summary>
    StartsWith,

    /// <summary>The shown text ends with the filter text, as plain characters.</summary>
    EndsWith,

    /// <summary>The filter text is a regular expression that matches somewhere in the shown text, in linear time;
    /// backreferences,
    /// lookarounds, and atomic groups are refused.</summary>
    Pattern,
}

/// <summary>
/// A filter text with its mode, checked once and matched many times: the one rule by which the base lists (Messages,
/// Jobs,
/// Commands) and their agent reads (<c>messages.list</c>, <c>jobs.list</c>, <c>commands.log</c>) decide whether a shown
/// text
/// passes. Immutable; thread-safe (a <see cref="Regex"/> instance is safe for concurrent matching).
/// </summary>
/// <remarks>
/// Create one matcher per filter change or per agent read, then call <see cref="Matches"/> per shown text of each
/// entry; an entry
/// passes when any of its shown texts matches. Contains, Starts with, and Ends with compare ordinally ignoring case, so
/// <c>.*</c>
/// is two characters there; Pattern builds a regular expression once, ignoring case with the invariant culture.
/// <para>Misuse: an empty text matches every non-null text in every mode; callers that mean "no filter" skip the
/// matcher instead.</para>
/// <para>Architecture: docs/architecture.md § BaseApp.Core (the core owns the matcher; the BaseApp pages use
/// it).</para>
/// </remarks>
/// <example>
/// <code>
/// if (!TextMatcher.TryCreate(text, mode, patternSize, out TextMatcher? matcher, out string? problem))
/// {
///     return new CommandError(CommandErrorCode.InvalidParameters, problem, "text");
/// }
///
/// bool shown = matcher.Matches(entry.Text) || matcher.Matches(entry.Source);
/// </code>
/// </example>
/// <seealso cref="BaseAppLimits.UiFilterPatternSize"/>
/// <seealso cref="TextMatchMode"/>
public sealed class TextMatcher
{
    #region Construction

    /// <summary>The longest text of the modes other than Pattern (a display rule of the filter box).</summary>
    /// <remarks>A display rule, not a limit: the bound protects no resource. A literal text longer than a shown text
    /// fails at the
    /// length check of the comparison, and the agent request size (<c>agent.requestSize</c>) bounds what an agent
    /// sends. 1,000
    /// characters hold a typed word or a pasted line, and the agent read takes the same bound as the box, so a filter a
    /// window keeps
    /// is never refused there. In Pattern mode the limit <c>ui.filterPatternSize</c> replaces it, because the cost of
    /// building a
    /// pattern grows with its length.
    /// Sync: NarrowBar.MaxTextLength of NetworkInspector.BaseApp (the maxlength of the box).
    /// </remarks>
    public const int MaxTextLength = 1_000;

    /// <summary>The options of every pattern: case ignored with the invariant culture, matched in linear
    /// time.</summary>
    private const RegexOptions _PatternOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions
        .NonBacktracking;

    /// <summary>The answer to a pattern that the linear-time engine refuses.</summary>
    private const string _Unsupported = "The pattern uses a construct this filter does not support (backreferences, lookarounds, atomic groups).";

    /// <summary>The regular expression of a Pattern matcher; null in the other modes.</summary>
    private readonly Regex? _Pattern;

    /// <summary>Holds a checked filter; only <see cref="TryCreate"/> calls it.</summary>
    /// <param name="text">The filter text.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="pattern">The built regular expression for <see cref="TextMatchMode.Pattern"/>, otherwise
    /// null.</param>
    private TextMatcher(string text, TextMatchMode mode, Regex? pattern)
    {
        Text = text;
        Mode = mode;
        _Pattern = pattern;
    }

    /// <summary>How the text matches.</summary>
    public TextMatchMode Mode { get; }

    /// <summary>The filter text as given; for Pattern the regular expression.</summary>
    public string Text { get; }

    /// <summary>Checks and builds a matcher; a pattern over the limit, an invalid pattern, or an unsupported construct
    /// gives
    /// false and the sentence to show.</summary>
    /// <param name="text">The filter text; empty matches every non-null text.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="patternSize">The live <c>ui.filterPatternSize</c>; read once, only in Pattern mode.</param>
    /// <param name="matcher">The matcher when the method returns <see langword="true"/>.</param>
    /// <param name="problem">When the method returns <see langword="false"/>, the one sentence to show: the hit
    /// sentence of
    /// <c>ui.filterPatternSize</c> (<see cref="BaseAppLimits.HitMessage(LimitDefinition, string, LimitValue)"/>),
    /// <c>The pattern is not valid: …</c>, the unsupported-construct sentence, or, in the other modes, the refusal of a
    /// text over
    /// <see cref="MaxTextLength"/> characters.</param>
    /// <returns><see langword="true"/> when the filter can be matched.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="patternSize"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    /// <remarks>Cost: none in the literal modes; in Pattern mode one parse and one build of the regular expression,
    /// linear in the
    /// length of the pattern, which the limit bounds.</remarks>
    public static bool TryCreate(string text, TextMatchMode mode, Limit patternSize, [NotNullWhen(
        true)] out TextMatcher? matcher,
        [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(patternSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)TextMatchMode.Pattern, nameof(mode));
        matcher = null;

        // The literal modes: only the display bound of the box applies; the same sentence as every other text bound of
        // the agent reads.
        if (mode != TextMatchMode.Pattern)
        {
            if (BaseCommandSet.CheckLength(text, MaxTextLength, "text") is { } refusal)
            {
                problem = refusal.Message;
                return false;
            }

            matcher = new TextMatcher(text, mode, null);
            problem = null;
            return true;
        }

        // The pattern limit is read once: the comparison and the hit sentence name the same value.
        LimitValue ceiling = patternSize.Value;
        if (text.Length > ceiling.Ceiling)
        {
            LimitDefinition definition = patternSize.Definition;
            problem = BaseAppLimits.HitMessage(definition, Invariant(
                $"The pattern holds {definition.Format(LimitValue.Of(text.Length))} characters"),
                ceiling);
            return false;
        }

        // Security: threat — a pattern comes from an agent or from a window's stored filter, and a pattern such as
        // (a+)+$ makes a
        // backtracking engine run for exponential time per entry, while a huge pattern makes the build itself costly
        // (denial of
        // service). Mitigation — NonBacktracking matches in time linear in the text and refuses the constructs that
        // need
        // backtracking; the limit ui.filterPatternSize bounds the build; no match timeout is needed, so an infinite one
        // keeps a
        // default timeout of the host process from turning a slow match into an exception. Rejected — a backtracking
        // engine with
        // a match timeout, which still burns the processor up to the timeout for every entry of a long list. Residual
        // risk — a
        // linear cost per entry and the memory of the engine's state cache, both bounded by the text and the pattern
        // size.
        try
        {
            matcher = new TextMatcher(text, mode, new Regex(text, _PatternOptions, Regex.InfiniteMatchTimeout));
            problem = null;
            return true;
        }
        catch (RegexParseException exception)
        {
            problem = Invariant($"The pattern is not valid: {exception.Message}");
            return false;
        }
        catch (NotSupportedException)
        {
            // NonBacktracking refuses backreferences, lookarounds, atomic groups, and conditionals at construction.
            problem = _Unsupported;
            return false;
        }
    }

    #endregion

    #region Matching

    /// <summary>Whether the shown text matches; false for null.</summary>
    /// <param name="value">One shown text of an entry, or null for a text the entry lacks.</param>
    /// <returns><see langword="true"/> when the text matches in <see cref="Mode"/>; <see langword="false"/> for
    /// null.</returns>
    /// <remarks>Perf: the per-entry call of a list refresh. The literal modes allocate nothing and cost at most
    /// O(text × filter); Pattern asks only whether a match exists (no captures), linear in the text.</remarks>
    public bool Matches(string? value)
    {
        if (value is null)
        {
            return false;
        }

        return Mode switch
        {
            TextMatchMode.Contains => value.Contains(Text, StringComparison.OrdinalIgnoreCase),
            TextMatchMode.StartsWith => value.StartsWith(Text, StringComparison.OrdinalIgnoreCase),
            TextMatchMode.EndsWith => value.EndsWith(Text, StringComparison.OrdinalIgnoreCase),
            _ => _Pattern!.IsMatch(value), // Non-null: TryCreate builds the regex for Pattern, the only other mode.
        };
    }

    #endregion

    #region Mode names

    /// <summary>The agent names of the modes, indexed by <see cref="TextMatchMode"/> value.</summary>
    /// <remarks>
    /// Invariant: the modes run from 0 without gaps, in this order. Sync: <see cref="TextMatchMode"/>.
    /// </remarks>
    private static readonly string[] _ModeNames = ["contains", "startsWith", "endsWith", "pattern"];

    /// <summary>The agent names of every mode, for a refusal: <c>contains, startsWith, endsWith, pattern</c>.</summary>
    internal static string ModeNames { get; } = string.Join(", ", _ModeNames);

    /// <summary>The agent parameter value of a mode: contains, startsWith, endsWith, pattern.</summary>
    /// <param name="value">The value an agent or a stored filter gives; null for none.</param>
    /// <param name="mode">The mode; <see cref="TextMatchMode.Contains"/> for null and when the method returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for null (the default Contains) and for one of the four names, ignoring case
    /// (ordinal);
    /// <see langword="false"/> for any other text, the empty one included.</returns>
    public static bool TryParseMode(string? value, out TextMatchMode mode)
    {
        mode = TextMatchMode.Contains;
        if (value is null)
        {
            return true;
        }

        for (int index = 0; index < _ModeNames.Length; index++)
        {
            if (string.Equals(value, _ModeNames[index], StringComparison.OrdinalIgnoreCase))
            {
                mode = (TextMatchMode)index;
                return true;
            }
        }

        return false;
    }

    /// <summary>The agent name of a mode.</summary>
    /// <param name="mode">A defined mode.</param>
    /// <returns>The name, for example <c>startsWith</c>.</returns>
    /// <exception cref="IndexOutOfRangeException"><paramref name="mode"/> is not a defined mode (a bug of the
    /// caller).</exception>
    internal static string NameOf(TextMatchMode mode) => _ModeNames[(int)mode];

    #endregion
}
