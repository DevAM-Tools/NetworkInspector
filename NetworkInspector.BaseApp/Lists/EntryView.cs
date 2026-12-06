// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The state color of an entry of an <see cref="EntryList{TItem}"/>: its stripe takes the base state color of
/// the tone; a
/// toned mark chip (<see cref="EntryView.MarkTone"/>) takes it for its text and frame.</summary>
/// <remarks>The color never carries the state alone: the entry's state word and the mark's word name it. Sync:
/// <c>Styles/lists.css</c> § Entry list (the <c>data-tone</c> values of the entry and of the mark chip: info, idle,
/// running, done,
/// warning, failed) and <see cref="EntryList{TItem}.ToneName"/>.</remarks>
public enum EntryTone : byte
{
    /// <summary>A neutral note (<c>--accent-text</c>).</summary>
    Info,

    /// <summary>Waits or rests (<c>--muted</c>).</summary>
    Idle,

    /// <summary>Works now (<c>--busy</c>).</summary>
    Running,

    /// <summary>Ended well (<c>--ok-line</c>).</summary>
    Done,

    /// <summary>Needs attention (<c>--busy</c>).</summary>
    Warning,

    /// <summary>Ended badly or broke (<c>--bad-line</c>).</summary>
    Failed,
}

/// <summary>How far the work of one entry of an <see cref="EntryList{TItem}"/> is: a bar with its percent, or, without
/// a known
/// total, a pulse with a short text and a tooltip.</summary>
/// <param name="Fraction">The done part from 0 to 1 (both included), drawn as a bar; null when the work knows no total,
/// drawn as a
/// pulse.</param>
/// <param name="Text">The short text beside the bar or the pulse, in the window language (<c>42 %</c>,
/// <c>no total</c>); not empty
/// or white space, because the bar or the pulse alone does not say in words how far the work is.</param>
/// <param name="Tip">The tooltip of the text, or null or empty for none.</param>
/// <exception cref="ArgumentOutOfRangeException"><paramref name="Fraction"/> is below 0, above 1, or not a
/// number.</exception>
/// <exception cref="ArgumentException"><paramref name="Text"/> is null, empty, or white space.</exception>
/// <remarks>
/// Immutable; thread-safe. The checks refuse programming errors of the owner (a bar beyond its ends, a progress without
/// words); the
/// properties are get-only, so no <c>with</c> copy bypasses them, and the <c>default</c> value (no text) is the one
/// unchecked value,
/// which <see cref="EntryView"/> refuses. Sync: <see cref="EntryList{TItem}"/> (the bar or <see cref="BusyPulse"/> with
/// <c>data-test=entry-progress</c> and <c>ni-entry-progress-text</c>) and <c>Styles/lists.css</c> § Entry list (the
/// progress area).
/// </remarks>
/// <example>
/// <code>
/// new EntryProgress(0.42, "42 %");
/// new EntryProgress(null, T.ProgressNoTotal, T.NoTotalTip);
/// </code>
/// </example>
/// <seealso cref="EntryView"/>
public readonly record struct EntryProgress(double? Fraction, string Text, string? Tip = null)
{
    /// <summary>The done part from 0 to 1, or null when the work knows no total.</summary>
    /// <remarks>NaN fails both comparisons, so it is named on its own; the infinities lie outside 0 to 1
    /// anyway.</remarks>
    public double? Fraction { get; } = Fraction is double value && (double.IsNaN(value) || value < 0 || value > 1)
        ? throw new ArgumentOutOfRangeException(nameof(Fraction), value, "The progress fraction of an entry is outside 0 to 1.")
        : Fraction;

    /// <summary>The short text beside the bar or the pulse; never empty for a constructed value.</summary>
    public string Text { get; } = string.IsNullOrWhiteSpace(Text)
        ? throw new ArgumentException("The progress text of an entry is empty.", nameof(Text))
        : Text;

    /// <summary>The tooltip of the text, or null for none (an empty text given to the constructor is null
    /// here).</summary>
    public string? Tip { get; } = string.IsNullOrEmpty(Tip)
        ? null
        : Tip;
}

/// <summary>A line of its own below the second line of an entry of an <see cref="EntryList{TItem}"/>, such as the
/// reason of a failed
/// plugin: muted, one line cut with an ellipsis, its tooltip the cut text (bounded by the shell's tooltip
/// rule).</summary>
/// <param name="Text">The text; not empty or white space, because an empty line would only take height. Rendered as
/// text, never as
/// markup.</param>
/// <param name="Test">The line's <c>data-test</c> value, the UI hook a browser journey finds it by
/// (<c>plugin-reason</c>), or null
/// for none; when set, a plain hook word of ASCII letters, digits, and <c>-</c>.</param>
/// <exception cref="ArgumentException">
/// <paramref name="Text"/> is null, empty, or white space (<c>The note of an entry is empty.</c>);
/// <paramref name="Test"/> is empty or holds another character (<c>The data-test value of an entry note is no plain
/// hook
/// word.</c>).</exception>
/// <remarks>Immutable; thread-safe. The checks refuse programming errors of the owner; the properties are get-only, so
/// no
/// <c>with</c> copy bypasses them, and the <c>default</c> value (no text) is the one unchecked value, which
/// <see cref="EntryView"/>
/// refuses. The hook rule keeps a hook a selector word a test can name without escaping.
/// Sync: <see cref="EntryList{TItem}"/>
/// (<c>ni-entry-note</c>, <c>data-note</c> on the entry) and <c>Styles/lists.css</c> § Entry list (the note
/// row).</remarks>
/// <example><code>new EntryNote(LineText(row.Reason), "plugin-reason");</code></example>
/// <seealso cref="EntryView"/>
public readonly record struct EntryNote(string Text, string? Test = null)
{
    /// <summary>The text; never empty for a constructed value.</summary>
    public string Text { get; } = string.IsNullOrWhiteSpace(Text)
        ? throw new ArgumentException("The note of an entry is empty.", nameof(Text))
        : Text;

    /// <summary>The <c>data-test</c> value of the line, or null for none.</summary>
    public string? Test { get; } = Test is null || IsHookWord(Test)
        ? Test
        : throw new ArgumentException("The data-test value of an entry note is no plain hook word.", nameof(Test));

    /// <summary>Whether a text is a plain hook word: at least one character, each an ASCII letter, an ASCII digit, or
    /// <c>-</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True for a plain hook word.</returns>
    internal static bool IsHookWord(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        foreach (char letter in text)
        {
            if (!char.IsAsciiLetterOrDigit(letter) && letter != '-')
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>What one entry of an <see cref="EntryList{TItem}"/> shows: a state stripe in the color of
/// <see cref="Tone"/> together
/// with <see cref="StateWord"/>, the main line <see cref="Title"/> followed by an optional instance badge
/// (<see cref="Instance"/>)
/// and an optional mark chip (<see cref="Mark"/> with its tooltip <see cref="MarkTip"/>, in the color of
/// <see cref="MarkTone"/>
/// when set), an optional muted second line <see cref="Detail"/> (with its own tooltip <see cref="DetailTip"/>), an
/// optional line of
/// its own below it (<see cref="Note"/>), trailing <see cref="Facts"/> (each optionally in a data palette color,
/// <see cref="FactColors"/>), an optional <see cref="Progress"/>, and its <see cref="Tools"/>.</summary>
/// <remarks>
/// Immutable after construction; thread-safe. The owner builds one per rendered row in
/// <see cref="EntryList{TItem}.Entry"/>, in the
/// window language, so a language change and a changed item show at the next render. Every text renders as text, never
/// as markup.
/// The record has an explicit constructor and get-only properties: a positional record could not check its values, and
/// a
/// <c>with</c> expression cannot set a get-only property, so no copy bypasses the checks.
/// </remarks>
/// <example>
/// <code>
/// new EntryView(EntryTone.Running, T.Running, job.Name, job.Status, [job.Elapsed],
///     [new Tool("cancel", T.Cancel, Icons.Stop, T.CancelTip, () => CancelAsync(job))]);
/// new EntryView(EntryTone.Failed, T.Error, message.Text, message.Source, instance: new TargetInstanceId("counter",
/// "1"),
///     mark: T.ReturnedMark, markTip: T.ReturnedMarkTip);
/// new EntryView(EntryTone.Info, T.Word("ui"), entry.Name, mark: T.Word("failed"), markTone: EntryTone.Failed,
///     progress: new EntryProgress(0.42, "42 %"));
/// new EntryView(EntryTone.Failed, T.Word("failed"), plugin.Title, plugin.Path, detailTip: plugin.Path,
///     note: new EntryNote(plugin.Reason, "plugin-reason"));
/// new EntryView(EntryTone.Done, T.Word("ok"), call.Name, facts: [call.Time, "rest", call.Duration], factColors: [null,
/// 2, null]);
/// </code>
/// </example>
/// <seealso cref="EntryTone"/>
/// <seealso cref="EntryProgress"/>
/// <seealso cref="Tool"/>
/// <seealso cref="InstanceBadge"/>
public sealed record EntryView
{
    /// <summary>Declares what one entry shows.</summary>
    /// <param name="tone">The state color; one of the declared <see cref="EntryTone"/> values.</param>
    /// <param name="stateWord">The state in words, in the window language (<c>running</c>); not empty or white space,
    /// because the
    /// word is what makes the state readable without color.</param>
    /// <param name="title">The main line; not empty or white space. Cut with an ellipsis where it does not fit; the
    /// tooltip shows it
    /// whole.</param>
    /// <param name="detail">The muted second line, or null or empty for none (the entry is then one line high).</param>
    /// <param name="facts">Short trailing facts (a duration, a count), or null or empty for none; no element
    /// null.</param>
    /// <param name="tools">The entry's tools, drawn by a <see cref="ToolRow"/> (ids unique), or null or empty for none;
    /// no element
    /// null.</param>
    /// <param name="instance">The instance the entry belongs to, shown as an <see cref="InstanceBadge"/> after the main
    /// line, or null
    /// for none.</param>
    /// <param name="mark">A short word shown as a chip after the badge (<c>new</c>), in the window language, or null
    /// for none; never
    /// empty or white space, because a chip without a word says nothing.</param>
    /// <param name="markTip">The tooltip of the mark, or null or empty for none; only together with
    /// <paramref name="mark"/>.</param>
    /// <param name="markTone">The color of the mark's text and frame (an outcome such as failed), or null for the plain
    /// muted chip;
    /// only together with <paramref name="mark"/>, one of the declared <see cref="EntryTone"/> values. The mark's word
    /// names it, so
    /// the color never carries it alone.</param>
    /// <param name="progress">The progress drawn after the facts (a bar with its percent, or a pulse without a total),
    /// or null for
    /// none; a constructed value (the <c>default</c> one has no text).</param>
    /// <param name="detailTip">The tooltip of the second line, shown on hover and focus even when the line is not cut
    /// (a full path),
    /// or null or empty for none (the line then shows its own text as tooltip only when it is cut); only together with
    /// <paramref name="detail"/>.</param>
    /// <param name="note">A line of its own below the second line (the reason of a failed plugin), or null for none; a
    /// constructed
    /// value (the <c>default</c> one has no text).</param>
    /// <param name="factColors">One data palette color per fact, by position: 1 to <see cref="DataPalette.Count"/>
    /// draws that fact's
    /// value in <c>--data-n</c> (a fact of a closed set such as a call's origin, so the list reads at a glance), null
    /// keeps the fact's
    /// plain color; or null or empty for no colored fact. When given and not empty, exactly as long as
    /// <paramref name="facts"/>. The
    /// fact's value names it, so the color never carries it alone.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tone"/> or <paramref name="markTone"/> is no
    /// declared
    /// value; a fact color is outside 1 to <see cref="DataPalette.Count"/> (<c>A fact color of an entry is no data
    /// palette
    /// color.</c>).</exception>
    /// <exception cref="ArgumentException"><paramref name="stateWord"/> or <paramref name="title"/> is null, empty, or
    /// white space;
    /// <paramref name="facts"/> or <paramref name="tools"/> holds a null element; <paramref name="mark"/> is empty or
    /// white space
    /// (<c>The mark of an entry is empty.</c>); <paramref name="markTip"/> is given without <paramref name="mark"/>
    /// (<c>The mark tip of an entry needs a mark.</c>); <paramref name="markTone"/> is given without
    /// <paramref name="mark"/> (<c>The mark tone of an entry needs a mark.</c>); <paramref name="progress"/> is the
    /// <c>default</c> value (<c>The progress of an entry has no text.</c>); <paramref name="detailTip"/> is given
    /// without <paramref name="detail"/> (<c>The detail tip of an entry needs a
    /// detail.</c>); <paramref name="note"/> is the <c>default</c> value (<c>The note of an entry has no text.</c>);
    /// <paramref name="factColors"/> is not empty and not as long as <paramref name="facts"/> (<c>The entry has 2 fact
    /// colors but 3
    /// facts.</c>).</exception>
    /// <remarks>The checks refuse programming errors of the owner's <see cref="EntryList{TItem}.Entry"/> function; the
    /// list shows
    /// such an entry as failed and writes one Error. Cost: one pass over the facts, the fact colors, and the
    /// tools.</remarks>
    public EntryView(EntryTone tone, string stateWord, string title, string? detail = null,
        IReadOnlyList<string>? facts = null,
        IReadOnlyList<Tool>? tools = null, TargetInstanceId? instance = null, string? mark = null, string? markTip =
            null,
        EntryTone? markTone = null, EntryProgress? progress = null, string? detailTip = null, EntryNote? note = null,
        IReadOnlyList<int?>? factColors = null)
    {
        if (!Enum.IsDefined(tone))
        {
            throw new ArgumentOutOfRangeException(nameof(tone), tone, "The entry tone is no declared EntryTone value.");
        }

        if (markTone is EntryTone toneOfMark && !Enum.IsDefined(toneOfMark))
        {
            throw new ArgumentOutOfRangeException(nameof(markTone), toneOfMark, "The mark tone is no declared EntryTone value.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(stateWord);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        // A null element would render an empty fact or break the tool row's id check at render time, far from the
        // owner's code.
        foreach (string fact in facts ?? [])
        {
            if (fact is null)
            {
                throw new ArgumentException("The facts of an entry hold a null element.", nameof(facts));
            }
        }

        foreach (Tool tool in tools ?? [])
        {
            if (tool is null)
            {
                throw new ArgumentException("The tools of an entry hold a null element.", nameof(tools));
            }
        }

        // A mark is a word or nothing: an empty chip would draw a frame without meaning. A tip without its mark has
        // nothing to
        // describe, so it is an owner bug, not an empty tooltip to drop silently.
        if (mark is not null && string.IsNullOrWhiteSpace(mark))
        {
            throw new ArgumentException("The mark of an entry is empty.", nameof(mark));
        }

        if (mark is null && !string.IsNullOrEmpty(markTip))
        {
            throw new ArgumentException("The mark tip of an entry needs a mark.", nameof(markTip));
        }

        // A tone colors a chip; without the chip there is nothing to color, so the owner mixed up its arguments.
        if (mark is null && markTone is not null)
        {
            throw new ArgumentException("The mark tone of an entry needs a mark.", nameof(markTone));
        }

        // The default value skipped the progress constructor: it has no text and would draw a bar without words.
        if (progress is { Text: null })
        {
            throw new ArgumentException("The progress of an entry has no text.", nameof(progress));
        }

        // A tooltip of the second line without that line has nothing to describe: the owner mixed up its arguments.
        if (string.IsNullOrEmpty(detail) && !string.IsNullOrEmpty(detailTip))
        {
            throw new ArgumentException("The detail tip of an entry needs a detail.", nameof(detailTip));
        }

        // The default value skipped the note constructor: it has no text and would draw an empty line.
        if (note is { Text: null })
        {
            throw new ArgumentException("The note of an entry has no text.", nameof(note));
        }

        _CheckFactColors(factColors, facts?.Count ?? 0);
        Tone = tone;
        StateWord = stateWord;
        Title = title;
        Detail = string.IsNullOrEmpty(detail)
            ? null
            : detail;
        Facts = facts ?? [];
        Tools = tools ?? [];
        Instance = instance;
        Mark = mark;
        MarkTip = string.IsNullOrEmpty(markTip)
            ? null
            : markTip;
        MarkTone = markTone;
        Progress = progress;
        DetailTip = string.IsNullOrEmpty(detailTip)
            ? null
            : detailTip;
        Note = note;
        FactColors = factColors ?? [];
    }

    /// <summary>
    /// Checks the fact colors against the facts (<see cref="EntryView(EntryTone, string, string, string?,
    /// IReadOnlyList{string}?,
    /// IReadOnlyList{Tool}?, TargetInstanceId?, string?, string?, EntryTone?, EntryProgress?, string?, EntryNote?,
    /// IReadOnlyList{int?}?)"/>).</summary>
    /// <param name="factColors">The colors, or null or empty for none.</param>
    /// <param name="factCount">The number of facts.</param>
    /// <exception cref="ArgumentException">The colors are not empty and not as long as the facts.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A color is no data palette color.</exception>
    private static void _CheckFactColors(IReadOnlyList<int?>? factColors, int factCount)
    {
        if (factColors is null || factColors.Count == 0)
        {
            return;
        }

        // The colors are by position: another count means the owner shifted one list against the other, and a fact
        // would take the
        // color of its neighbor.
        if (factColors.Count != factCount)
        {
            throw new ArgumentException(Invariant($"The entry has {factColors.Count} fact colors but {factCount} facts."), nameof(factColors));
        }

        // Security: only a palette number reaches the page's data-color attribute (PaletteValue), so no owner value
        // builds a selector.
        foreach (int? color in factColors)
        {
            if (!DataPalette.IsColor(color))
            {
                throw new ArgumentOutOfRangeException(nameof(factColors), color, "A fact color of an entry is no data palette color.");
            }
        }
    }

    /// <summary>The <c>data-color</c> values of the palette numbers: <c>_PaletteValues[n - 1]</c> is
    /// <c>n</c>.</summary>
    /// <remarks>Perf: built once, so a render formats no number per colored fact or chip.</remarks>
    private static readonly string[] _PaletteValues = _BuildPaletteValues();

    /// <summary>Builds <see cref="_PaletteValues"/>.</summary>
    /// <returns>The texts <c>1</c> to <see cref="DataPalette.Count"/>.</returns>
    private static string[] _BuildPaletteValues()
    {
        string[] values = new string[DataPalette.Count];
        for (int number = 1; number <= values.Length; number++)
        {
            values[number - 1] = number.ToString(CultureInfo.InvariantCulture);
        }

        return values;
    }

    /// <summary>The <c>data-color</c> attribute value of a data palette color: an entry's fact
    /// (<see cref="FactColors"/>) and a filter
    /// chip (<see cref="NarrowChoice.Color"/>) write it, and <c>Styles/lists.css</c> draws the text in
    /// <c>--data-n</c>.</summary>
    /// <param name="color">1 to <see cref="DataPalette.Count"/>, or null for none.</param>
    /// <returns>The number as text (<c>3</c>), or null (no attribute: the plain color) for null or a number outside the
    /// palette.</returns>
    /// <remarks>
    /// Security: the value comes from a fixed table, never from the number's own formatting of owner data. Sync:
    /// <c>Styles/lists.css</c> § Entry list (the <c>data-color</c> rules 1 to 10),
    /// <see cref="DataPalette.Count"/>.</remarks>
    internal static string? PaletteValue(int? color) => color is int number && DataPalette.IsColor(number)
        ? _PaletteValues[number - 1]
        : null;

    /// <summary>The state color of the stripe.</summary>
    public EntryTone Tone { get; }

    /// <summary>The state in words; never empty.</summary>
    public string StateWord { get; }

    /// <summary>The main line; never empty.</summary>
    public string Title { get; }

    /// <summary>The muted second line, or null for none (an empty text given to the constructor is null
    /// here).</summary>
    public string? Detail { get; }

    /// <summary>The trailing facts in order; empty for none.</summary>
    public IReadOnlyList<string> Facts { get; }

    /// <summary>The tools in order; empty for none.</summary>
    public IReadOnlyList<Tool> Tools { get; }

    /// <summary>The instance shown as a badge after the main line, or null for none.</summary>
    public TargetInstanceId? Instance { get; }

    /// <summary>The word of the mark chip after the badge, or null for none; never empty or white space.</summary>
    public string? Mark { get; }

    /// <summary>The tooltip of the mark chip, or null for none (always null while <see cref="Mark"/> is null; an empty
    /// text given
    /// to the constructor is null here).</summary>
    public string? MarkTip { get; }

    /// <summary>The color of the mark chip, or null for the plain muted chip; always null while <see cref="Mark"/> is
    /// null.</summary>
    public EntryTone? MarkTone { get; }

    /// <summary>The progress drawn after the facts, or null for none.</summary>
    public EntryProgress? Progress { get; }

    /// <summary>The tooltip of the second line, or null for none (always null while <see cref="Detail"/> is null; an
    /// empty text given
    /// to the constructor is null here).</summary>
    public string? DetailTip { get; }

    /// <summary>The line of its own below the second line, or null for none.</summary>
    public EntryNote? Note { get; }

    /// <summary>The data palette color of each fact by position (1 to <see cref="DataPalette.Count"/>, or null for the
    /// plain color);
    /// empty when no fact is colored, else exactly as long as <see cref="Facts"/>.</summary>
    public IReadOnlyList<int?> FactColors { get; }
}
