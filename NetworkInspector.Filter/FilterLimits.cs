// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter;

/// <summary>Profile settings read at the start of each filter compilation. Stackless parsing uses the catalog
/// defaults.</summary>
public static class FilterLimits
{
    /// <summary>Maximum length of the entire filter expression in UTF-16 code units, including whitespace.</summary>
    /// <remarks>The profile default of 65,536 bounds token and literal storage before parsing editor or command
    /// input.</remarks>
    public static LimitDefinition MaxExpressionLength { get; } = new(
        "filter.maxExpressionLength", LimitUnits.Count, defaultValue: 65_536, minimum: 1, maximum: int.MaxValue,
        new LimitTexts(
            Title: "Longest filter expression",
            Description: "The length of the complete filter text in UTF-16 code units, including spaces and literal values.",
            Reason: "Tokenizing long expressions consumes memory before the parser can count terms or nesting levels.",
            Benefit: "The compiler and completion engine report an oversized expression before processing its text.",
            SmallerValues: "A limit of 500 refuses an expression of 501 code units.",
            LargerValues: "A limit of 100000 accepts larger lists of literal values and can use more memory.",
            OffEffect: "Input of any representable length can use memory and processing time during compilation and completion."));

    /// <summary>Maximum nested grammar constructs in a single expression.</summary>
    public static LimitDefinition Nesting { get; } = new(
        "filter.nesting", LimitUnits.Count, defaultValue: 64, minimum: 1, maximum: int.MaxValue,
        new LimitTexts(
            Title: "Filter nesting depth",
            Description: "The number of nested parentheses, negations, scope bodies and flank gates allowed in a filter.",
            Reason: "Parsing and evaluating nested operations consumes call stack space.",
            Benefit: "Deeply nested input produces a positioned error while compiling.",
            SmallerValues: "A limit of 8 accepts eight nested parentheses.",
            LargerValues: "A limit of 128 accepts 100 nested parentheses and requires more call stack space.",
            OffEffect: "Deep nesting can exhaust the call stack and stop the process."));

    /// <summary>Maximum predicate terms in a single expression.</summary>
    public static LimitDefinition Terms { get; } = new(
        "filter.terms", LimitUnits.Count, defaultValue: 1024, minimum: 1, maximum: int.MaxValue,
        new LimitTexts(
            Title: "Filter term count",
            Description: "The number of comparisons, presence tests, scopes and other terms allowed in a filter.",
            Reason: "Long boolean expressions require more memory and deeper evaluation trees.",
            Benefit: "The compiler identifies the first excess term.",
            SmallerValues: "A limit of 2 accepts two terms joined by and.",
            LargerValues: "A limit of 2048 accepts a chain of 1500 terms and costs more time and memory.",
            OffEffect: "A very long expression can exhaust memory or the call stack."));

    /// <summary>Maximum time for one regular-expression match, in milliseconds.</summary>
    public static LimitDefinition RegexTimeout { get; } = new(
        "filter.regexTimeout", LimitUnits.Duration, defaultValue: 1000, minimum: 1, maximum: int.MaxValue - 1,
        new LimitTexts(
            Title: "Filter regular expression time limit",
            Description: "The time allowed for a backtracking pattern to match one field value.",
            Reason: "A slow pattern can hold up processing of the capture.",
            Benefit: "A timed out match returns a filter error.",
            SmallerValues: "A 10 ms limit can interrupt a complex pattern on long field values.",
            LargerValues: "A limit of 5 s lets a slow match delay later packets for up to five seconds.",
            OffEffect: "A slow match can hold up packet processing indefinitely."));

    /// <summary>The filter settings registered for a profile.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = [MaxExpressionLength, Nesting, Terms, RegexTimeout];

    /// <summary>Registers the filter settings before building the stack and returns any warnings from persisted
    /// values.</summary>
    /// <param name="settings">The profile manager used by the stack builder.</param>
    public static IReadOnlyList<SettingsLoadWarning> Register(SettingsManager settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        List<SettingsLoadWarning> warnings = [];
        SettingsRegistrar registrar = new(settings);
        foreach (LimitDefinition definition in All)
        {
            if (settings.GetSetting(definition.Key) is null
                && registrar.RegisterLimit(definition).Warning is { } warning)
            {
                warnings.Add(warning);
            }
        }
        return warnings;
    }

    /// <summary>Reads one effective value for a compilation.</summary>
    internal static LimitValue Read(LimitDefinition definition, IStack? stack) =>
        stack?.Settings.GetLiveLimit(definition.Key)?.Value
        ?? definition.DefaultValue;

    /// <summary>Checks the source length before examining its contents. Uses one settings snapshot for the decision and
    /// diagnostic.</summary>
    internal static FilterError? CheckExpressionLength(string expression, IStack? stack)
    {
        LimitValue limit = Read(MaxExpressionLength, stack);
        if (expression.Length <= limit.Ceiling)
        {
            return null;
        }

        string measured = Invariant($"Filter expression has {expression.Length} UTF-16 code units");
        int start = (int)limit.Value;
        // Keep UTF-16 surrogate pairs intact: if the ceiling lands on a low surrogate, step back one code unit.
        if (start > 0 && start < expression.Length && char.IsLowSurrogate(expression[start]))
        {
            start--;
        }

        return FilterError.InvalidValue(
            MaxExpressionLength.HitMessage(measured, limit),
            start,
            expression.Length - start);
    }

    /// <summary>Reads the timeout once, converting the off state to the regex engine's infinite timeout.</summary>
    internal static TimeSpan MatchTimeout(IStack? stack)
    {
        LimitValue value = Read(RegexTimeout, stack);
        return value.IsOff
            ? Regex.InfiniteMatchTimeout
            : TimeSpan.FromMilliseconds(value.Value);
    }

    /// <summary>Reports the timeout of the compiled pattern, including a per-compilation override.</summary>
    internal static FilterError TimeoutError(RegexMatchTimeoutException error) =>
        FilterError.Runtime(RegexTimeout.HitMessage("Regular expression timed out", LimitValue.Of((long)error.MatchTimeout.TotalMilliseconds)));
}
