// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>One choice of a <see cref="NarrowFacet"/>: a chip of the <see cref="NarrowBar"/> that narrows the list to
/// the entries
/// with this value.</summary>
/// <param name="Value">The value the page matches, unique within its facet, not empty (<c>error</c>, <c>counter:1</c>);
/// also the
/// chip's <c>data-choice</c> and the stored form of the narrowing.</param>
/// <param name="Label">The chip's text in the window language (<c>Error</c>).</param>
/// <param name="Count">How many entries have this value and pass every other active narrowing, 0 or more; shown after
/// the label.</param>
/// <param name="Color">The data palette color of the chip's text, 1 to <see cref="DataPalette.Count"/>
/// (<c>--data-n</c>), or null
/// for the plain chip: give it the color the entries give the same value (<see cref="EntryView.FactColors"/>), so the
/// chips read as
/// the legend of the list. The label names the value, so the color never carries it alone; a pressed chip takes the
/// pressed fill and
/// a hovered one the plain chip color, because the palette colors are made for the panel, not for those fills.</param>
/// <remarks>The bar checks the values when it receives them (<see cref="NarrowBar.CheckFacets"/>): a page bug throws
/// there.</remarks>
/// <seealso cref="NarrowFacet"/>
public sealed record NarrowChoice(string Value, string Label, long Count, int? Color = null);

/// <summary>One group of chips of a <see cref="NarrowBar"/>: what the list can be narrowed by besides the text (type,
/// state,
/// instance).</summary>
/// <param name="Id">The facet id, unique within the bar, not empty (<c>type</c>); the group's <c>data-facet</c> and the
/// key of the
/// picked values in <see cref="NarrowState.Picked"/> and in the stored narrowing.</param>
/// <param name="Label">The group's label and accessible name in the window language (<c>Type</c>); never the word
/// facet.</param>
/// <param name="Choices">The chips in their shown order; values unique.</param>
/// <param name="Multiple">Whether several chips can be pressed at once (an entry passes when it has any pressed value);
/// <see langword="false"/>: pressing a chip replaces the pressed one.</param>
/// <seealso cref="NarrowChoice"/>
/// <seealso cref="NarrowState"/>
public sealed record NarrowFacet(string Id, string Label, IReadOnlyList<NarrowChoice> Choices, bool Multiple = true);

/// <summary>What a <see cref="NarrowBar"/> filters by now: the text with its mode, the matcher the bar built from both,
/// and the
/// pressed values per facet. An entry passes when one of its shown texts matches <see cref="Matcher"/> (without a
/// matcher the text
/// hides nothing) and, for every facet with pressed values, it has one of them.</summary>
/// <param name="Text">The filter text as typed, empty for none; never null.</param>
/// <param name="Picked">The pressed values per facet id; a facet without pressed values is absent or empty. Never
/// null.</param>
/// <param name="Mode">How the text matches; a defined <see cref="TextMatchMode"/>.</param>
/// <param name="Matcher">The matcher of <paramref name="Text"/> in <paramref name="Mode"/>; null when the text is empty
/// or cannot be
/// matched (an invalid or too long pattern: the bar names why under the field, and the text hides nothing).</param>
/// <exception cref="ArgumentNullException"><paramref name="Text"/> or <paramref name="Picked"/> is null.</exception>
/// <exception cref="ArgumentOutOfRangeException"><paramref name="Mode"/> is not a defined mode.</exception>
/// <exception cref="ArgumentException"><paramref name="Matcher"/> holds another text or mode than the state, or matches
/// an empty
/// text.</exception>
/// <remarks>Immutable by contract: the bar builds a new state for every change and never changes one it raised, and a
/// page reads it
/// only. The properties are get-only, so no <c>with</c> copy bypasses the checks. Match with <see cref="Matcher"/>,
/// never with the text
/// itself, so the page and the agent reads (<c>messages.list</c>, <c>jobs.list</c>, <c>commands.log</c>) follow one
/// rule; render the
/// text as text: it comes from a person or from the window's stored filter. Perf: the bar builds the matcher once per
/// change of the
/// text or mode (a pattern is parsed once); a chip keeps the matcher of the state before it.</remarks>
/// <seealso cref="NarrowBar"/>
/// <seealso cref="TextMatcher"/>
public sealed record NarrowState(string Text, IReadOnlyDictionary<string, IReadOnlySet<string>> Picked,
    TextMatchMode Mode, TextMatcher? Matcher)
{
    /// <summary>The filter text; empty for none.</summary>
    public string Text { get; } = Text ?? throw new ArgumentNullException(nameof(Text));

    /// <summary>The pressed values per facet id.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Picked { get; } = Picked
        ?? throw new ArgumentNullException(nameof(Picked));

    /// <summary>How the text matches.</summary>
    public TextMatchMode Mode { get; } = _Defined(Mode);

    /// <summary>The matcher of <see cref="Text"/> in <see cref="Mode"/>; null when the text hides nothing (empty, or it
    /// cannot match).</summary>
    public TextMatcher? Matcher { get; } = _Holding(Matcher, Text, Mode);

    /// <summary>Nothing filtered: no text, no pressed value, the mode Contains.</summary>
    public static NarrowState Empty { get; } = new(string.Empty, FrozenDictionary<string, IReadOnlySet<string>>.Empty,
        TextMatchMode.Contains, null);

    /// <summary>Whether the state filters nothing: the text is empty and no facet has a pressed value (the mode alone
    /// filters
    /// nothing).</summary>
    /// <remarks>Computed once at construction (the state never changes): O(facets).</remarks>
    public bool IsEmpty { get; } = _NarrowsNothing(Text, Picked);

    /// <summary>Checks a mode of the constructor.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns><paramref name="mode"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not defined.</exception>
    private static TextMatchMode _Defined(TextMatchMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)TextMatchMode.Pattern, nameof(mode));
        return mode;
    }

    /// <summary>Checks that a matcher of the constructor holds the state's text and mode.</summary>
    /// <param name="matcher">The matcher, or null.</param>
    /// <param name="text">The state's text, or null (the constructor refuses it).</param>
    /// <param name="mode">The state's mode.</param>
    /// <returns><paramref name="matcher"/>.</returns>
    /// <exception cref="ArgumentException">The matcher holds another text or mode, or the text is empty.</exception>
    /// <remarks>Invariant: a page that matches with <see cref="Matcher"/> filters by exactly the text and mode the bar
    /// shows.</remarks>
    private static TextMatcher? _Holding(TextMatcher? matcher, string? text, TextMatchMode mode)
    {
        if (matcher is not null && (string.IsNullOrEmpty(text) || matcher.Mode != mode || !string.Equals(matcher.Text,
            text, StringComparison.Ordinal)))
        {
            throw new ArgumentException("The matcher of a filter state must hold its text and mode.", nameof(matcher));
        }

        return matcher;
    }

    /// <summary>Whether a value of a facet is pressed.</summary>
    /// <param name="facet">The facet id.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the facet's pressed values hold <paramref name="value"/>
    /// (ordinal).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="facet"/> or <paramref name="value"/> is
    /// null.</exception>
    public bool Has(string facet, string value)
    {
        ArgumentNullException.ThrowIfNull(facet);
        ArgumentNullException.ThrowIfNull(value);
        return Picked.TryGetValue(facet, out IReadOnlySet<string>? values) && values.Contains(value);
    }

    /// <summary>Whether a text and pressed values narrow nothing.</summary>
    /// <param name="text">The text, or null (the constructor refuses it right after).</param>
    /// <param name="picked">The pressed values, or null (the constructor refuses it right after).</param>
    /// <returns><see langword="true"/> for an empty text and no pressed value.</returns>
    private static bool _NarrowsNothing(string? text, IReadOnlyDictionary<string, IReadOnlySet<string>>? picked)
    {
        if (!string.IsNullOrEmpty(text))
        {
            return false;
        }

        // A facet may stay in the map with an empty set; only a pressed value narrows.
        foreach (KeyValuePair<string, IReadOnlySet<string>> facet in picked ?? FrozenDictionary<string,
            IReadOnlySet<string>>.Empty)
        {
            if (facet.Value is { Count: > 0 })
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// The filter bar of an entry list: a field <c>Filter</c> that filters after 150 ms of quiet, with a mode button whose
/// menu picks how
/// the text matches (Contains, Starts with, Ends with, Pattern; <see cref="TextMatcher"/>) and, under the field, the
/// sentence that
/// names a text that cannot match (an invalid or too long pattern; such a text hides nothing); one group of chips per
/// <see cref="NarrowFacet"/> (each chip with its count and <c>aria-pressed</c>; at most <see cref="MaxChoicesShown"/>
/// per group, then
/// a line that counts the rest and points to the field), how many entries the filter hides
/// (<see cref="Hidden"/>, only while something is filtered), and one tool that clears it (disabled with
/// <c>Nothing is filtered</c>
/// while nothing is). Below the tablet band (744 layout px) the field and the chips fold behind the bar's Filter tool;
/// the hidden count and the clear
/// tool stay.
/// The page owns the matching: the bar raises <see cref="NarrowChanged"/> with the new <see cref="NarrowState"/>, whose
/// <see cref="NarrowState.Matcher"/> the bar built once for the text and mode.
/// </summary>
/// <remarks>
/// <para>The filter belongs to the window: it lives in the tab's session storage under <c>ni.narrow.{PageId}</c>, so a
/// reload of
/// the window keeps it and another window never sees it; the circuit holds no shared filter. On the first interactive
/// render the
/// bar reads the stored filter, keeps only what the facets offer, a known mode (else Contains), and a text within the
/// bound of its
/// mode, and raises <see cref="NarrowChanged"/> once; every later change is stored again (nothing stored for an empty
/// filter in the
/// mode Contains). Storage the browser refuses means no persistence, no error. A pattern is checked against the live
/// limit
/// <c>ui.filterPatternSize</c>, read through the composition's settings at each build of a matcher.</para>
/// <para>Thread safety: a component; every member runs on the window's circuit (the quiet time awaits on it, one
/// <see cref="CancellationTokenSource"/> per bar). Render mode: its parent's (Interactive Server in the shell); the
/// prerender shows
/// the bar empty.</para>
/// <para>Misuse: <see cref="PageId"/> and <see cref="Facets"/> are required; an empty page id, duplicate facet ids or
/// choice values,
/// an empty id, value, or label, a negative count, or a negative <see cref="Hidden"/> throws in <c>OnParametersSet</c>
/// (a bug of the
/// page).</para>
/// <para>
/// Sync: NarrowBar.razor (data-test=narrow-bar, narrow-text, data-facet, data-choice, aria-pressed, narrow-more,
/// narrow-hidden,
/// data-tool narrow-clear, narrow-toggle, and filter-mode, data-mode, data-test=filter-problem), NarrowBar.razor.js
/// (<c>read</c>,
/// <c>write</c>, <c>hideTip</c>, the key prefix), the mode names of TextMatcher.TryParseMode of
/// NetworkInspector.BaseApp.Core
/// (<see cref="ModeName"/>, the stored <c>match</c>), Styles/lists.css § Narrow bar, README § Lists (filter
/// bar).</para>
/// </remarks>
/// <example><code>
/// &lt;NarrowBar PageId="@BasePages.MessagesId" Facets="_Facets" Hidden="_Source.Hidden" NarrowChanged="_OnNarrowAsync"
/// /&gt;
/// </code>
/// The page builds the facets with their counts per refresh and narrows its row source in <c>_OnNarrowAsync</c>.
/// </example>
/// <seealso cref="NarrowState"/>
/// <seealso cref="NarrowFacet"/>
public sealed partial class NarrowBar : IAsyncDisposable
{
    #region Parameters and state

    /// <summary>
    /// The module address. Sync: <c>NarrowBar.razor.js</c> (<c>read</c>, <c>write</c>, <c>hideTip</c>).
    /// </summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Components/Shared/NarrowBar.razor.js";

    /// <summary>The most characters of a filter text in the modes other than Pattern: the field's <c>maxlength</c>
    /// there and the bound
    /// of a restored or received text (also the Licenses filter's bound).</summary>
    /// <remarks>A display rule of the filter field, not a limit: it is <see cref="TextMatcher.MaxTextLength"/>, the
    /// bound of the agent
    /// reads in the literal modes, so a filter the window keeps is never refused by the agent read of the same list. In
    /// Pattern mode
    /// the live <c>ui.filterPatternSize</c> replaces it (<see cref="_TextBound"/>).</remarks>
    internal const int MaxTextLength = TextMatcher.MaxTextLength;

    /// <summary>The modes in the order of the mode menu.</summary>
    private static readonly TextMatchMode[] _Modes = [TextMatchMode.Contains, TextMatchMode.StartsWith, TextMatchMode
        .EndsWith, TextMatchMode.Pattern];

    /// <summary>The agent and stored names of the modes, indexed by <see cref="TextMatchMode"/> value.</summary>
    /// <remarks>
    /// Sync: the names TextMatcher.TryParseMode of NetworkInspector.BaseApp.Core reads (its own list is internal to
    /// that
    /// assembly); both must stay equal, or a stored mode restores as Contains and the page names a mode the agents do
    /// not know.</remarks>
    private static readonly string[] _ModeNames = ["contains", "startsWith", "endsWith", "pattern"];

    /// <summary>The most chips one facet shows; a facet with more shows its pressed chips and the highest counts, and a
    /// line that
    /// counts the rest (<see cref="ShownChoices"/>).</summary>
    /// <remarks>A display rule, not a limit: the bound protects no resource, it keeps a group readable. A person scans
    /// about 20 chips;
    /// a list with hundreds of sources would bury the list under its chips, and the text box reaches every value the
    /// cap hides (it
    /// matches the source too). Sync: README § Lists (narrow bar, the cap).</remarks>
    internal const int MaxChoicesShown = 20;

    /// <summary>The quiet time after the last keystroke before the text narrows: typing a word narrows once, not once
    /// per letter.</summary>
    private static readonly TimeSpan _QuietTime = TimeSpan.FromMilliseconds(150);

    /// <summary>The JSON form of the stored narrowing: camel case names; at most 4 levels deep, because the stored
    /// shape is 3 deep (the
    /// object, the picked map, a value list), so a deeper value is no narrowing of this bar and fails the parse
    /// early.</summary>
    private static readonly JsonSerializerOptions _StoredJson = new(JsonSerializerDefaults.Web) { MaxDepth = 4 };

    /// <summary>Numbers the bars of the process, so each bar's foldable part has its own element id
    /// (<c>aria-controls</c>) and its mode
    /// menu its own popover id.</summary>
    /// <remarks>Shared by every circuit: <see cref="Interlocked.Increment(ref long)"/> is the one access.</remarks>
    private static long _Bars;

    /// <summary>The element id of this bar's foldable part (the filter field and the chips).</summary>
    private readonly string _BodyId;

    /// <summary>The popover id of this bar's mode menu; a window shows one popover at a time.</summary>
    private readonly string _ModeMenuId;

    /// <summary>Numbers the bar: its element id and its popover id.</summary>
    public NarrowBar()
    {
        long number = Interlocked.Increment(ref _Bars);
        _BodyId = Invariant($"ni-narrow-{number}");
        _ModeMenuId = Invariant($"ni-filter-mode-{number}");
    }

    /// <summary>The id of the page the bar narrows: the key of the stored narrowing. Required, not empty.</summary>
    [Parameter, EditorRequired]
    public string PageId { get; set; } = null!;

    /// <summary>The chip groups in their shown order, with the counts of this refresh. Required.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<NarrowFacet> Facets { get; set; } = null!;

    /// <summary>How many entries the narrowing hides now, 0 or more; shown only while something is narrowed.</summary>
    [Parameter]
    public long Hidden { get; set; }

    /// <summary>Raised with the new narrowing after each change (text after its quiet time, chip, clear) and once after
    /// the restore.</summary>
    [Parameter]
    public EventCallback<NarrowState> NarrowChanged { get; set; }

    /// <summary>The circuit's script runtime (the storage module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The composition: the live <c>ui.filterPatternSize</c> of the application settings.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's popover state (the mode menu).</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The filter the page got last.</summary>
    private NarrowState _State = NarrowState.Empty;

    /// <summary>The text in the field: ahead of <see cref="_State"/> during the quiet time.</summary>
    private string _Text = string.Empty;

    /// <summary>The mode in use: the mode of <see cref="_State"/>, picked from the mode menu or restored.</summary>
    private TextMatchMode _Mode = TextMatchMode.Contains;

    /// <summary>Why the text of <see cref="_State"/> cannot match (the sentence under the field), or null.</summary>
    private string? _Problem;

    /// <summary>The live <c>ui.filterPatternSize</c>, set in <see cref="OnInitialized"/>.</summary>
    private Limit _PatternSize = null!;

    /// <summary>Ends the running quiet time when the person types again, presses a chip, clears, or the bar goes
    /// away.</summary>
    private CancellationTokenSource? _Quiet;

    /// <summary>The imported storage module, once loaded.</summary>
    private IJSObjectReference? _Module;

    /// <summary>Whether the folded part shows on a phone (the Filter tool's state).</summary>
    private bool _Open;

    /// <summary>Whether the component was disposed.</summary>
    private bool _Disposed;

    /// <summary>The base texts in the window language now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Whether the clear tool does something now: a narrowing is active or a text waits for its quiet
    /// time.</summary>
    private bool _CanClear => !_State.IsEmpty || _Text.Length > 0;

    /// <summary>The attributes of the clear tool: its hook and its tooltip (the consequence, or the reason while
    /// disabled).</summary>
    private Dictionary<string, object> _ClearHooks => new(2, StringComparer.Ordinal)
    {
        ["data-tool"] = "narrow-clear",
        ["data-tip"] = _CanClear
            ? _T.NarrowClearTip
            : _T.NothingNarrowed,
    };

    /// <summary>The attributes of the Filter tool: its hook, whether the folded part shows, and, while it shows, no
    /// tooltip.</summary>
    /// <remarks>On a phone the tool's tooltip (its accessible name, which <see cref="IconButton"/> puts into
    /// <c>data-tip</c>) opened
    /// below the tool and covered the text box the tool had just shown. While the part shows, <c>data-tip</c> is
    /// <see langword="false"/>: the renderer then drops the attribute the button set (the last attribute wins, and
    /// false renders
    /// none), so the tool keeps only its accessible name and <c>aria-expanded</c>. <see cref="_ToggleOpenAsync"/> also
    /// hides a tip
    /// that is already showing.</remarks>
    private Dictionary<string, object> _ToggleHooks
    {
        get
        {
            Dictionary<string, object> hooks = new(4, StringComparer.Ordinal)
            {
                ["data-tool"] = "narrow-toggle",
                ["aria-controls"] = _BodyId,
                ["aria-expanded"] = _Open
                    ? "true"
                    : "false",
            };
            if (_Open)
            {
                hooks["data-tip"] = false;
            }

            return hooks;
        }
    }

    /// <summary>The attributes of the mode button: its hook, the popover it opens, and whether that menu is
    /// open.</summary>
    private Dictionary<string, object> _ModeHooks => new(4, StringComparer.Ordinal)
    {
        ["data-tool"] = "filter-mode",
        ["data-popover-trigger"] = _ModeMenuId,
        ["aria-haspopup"] = "menu",
        ["aria-expanded"] = _Popovers.IsOpen(_ModeMenuId)
            ? "true"
            : "false",
    };

    /// <summary>The field's <c>maxlength</c> and the bound of a received text: <see cref="MaxTextLength"/> in the
    /// literal modes; in
    /// Pattern mode one character past the live <c>ui.filterPatternSize</c>, or none while the limit is off.</summary>
    /// <remarks>Never truncate silently: a box that stopped at the limit would cut a longer paste without a word, so in
    /// Pattern mode
    /// the box takes one character more and the matcher names the limit with its hit sentence. The limit's hard range
    /// ends at
    /// 65,536, so the sum cannot overflow. With the limit off the circuit's message size bounds what the browser
    /// sends.</remarks>
    private long? _TextBound => BoundOf(_Mode, _PatternSize);

    #endregion

    #region Lifecycle

    /// <summary>Reads the live pattern limit once (the holder follows every later change) and follows the window's
    /// popovers, so the
    /// mode button says whether its menu is open.</summary>
    protected override void OnInitialized()
    {
        _PatternSize = _Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
            .UiFilterPatternSize.Key)!; // Non-null: core limit.
        _Popovers.Changed += _OnPopovers;
    }

    /// <summary>Renders again when a popover opened or closed (the mode button's <c>aria-expanded</c>).</summary>
    private void _OnPopovers() => StateHasChanged();

    /// <summary>Checks the parameters.</summary>
    /// <exception cref="ArgumentException"><see cref="PageId"/> is null or empty, or a facet breaks a rule of
    /// <see cref="CheckFacets"/> (a bug of the page).</exception>
    /// <exception cref="ArgumentNullException"><see cref="Facets"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="Hidden"/> is negative.</exception>
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrEmpty(PageId, nameof(PageId));
        CheckFacets(Facets);
        ArgumentOutOfRangeException.ThrowIfNegative(Hidden, nameof(Hidden));
    }

    /// <summary>Checks the facets a page passes: ids, values, and labels not empty, ids unique in the bar, values
    /// unique in their
    /// facet, counts 0 or more, colors in the data palette or none.</summary>
    /// <param name="facets">The facets.</param>
    /// <exception cref="ArgumentNullException"><paramref name="facets"/>, a facet, its choices, or a choice is
    /// null.</exception>
    /// <exception cref="ArgumentException">An id, value, or label is empty; an id or a value repeats (the chips and the
    /// stored
    /// narrowing are keyed by them).</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative; a color is outside 1 to
    /// <see cref="DataPalette.Count"/>.</exception>
    /// <remarks>Cost: O(facets² + choices²) per facet without allocation; a bar has a few facets of at most some dozen
    /// choices.</remarks>
    internal static void CheckFacets(IReadOnlyList<NarrowFacet> facets)
    {
        ArgumentNullException.ThrowIfNull(facets);
        for (int index = 0; index < facets.Count; index++)
        {
            NarrowFacet facet = facets[index] ?? throw new ArgumentNullException(nameof(facets), "A facet of the narrow bar is null.");
            ArgumentException.ThrowIfNullOrEmpty(facet.Id, nameof(facets));
            ArgumentException.ThrowIfNullOrWhiteSpace(facet.Label, nameof(facets));
            ArgumentNullException.ThrowIfNull(facet.Choices, nameof(facets));

            // Ids repeat only by a page bug: two groups would share one key of the picked values.
            for (int earlier = 0; earlier < index; earlier++)
            {
                if (string.Equals(facets[earlier].Id, facet.Id, StringComparison.Ordinal))
                {
                    throw new ArgumentException(Invariant($"The narrow bar has the facet {facet.Id} twice."), nameof(facets));
                }
            }

            _CheckChoices(facet);
        }
    }

    /// <summary>Checks the choices of one facet (<see cref="CheckFacets"/>).</summary>
    /// <param name="facet">The facet.</param>
    private static void _CheckChoices(NarrowFacet facet)
    {
        for (int index = 0; index < facet.Choices.Count; index++)
        {
            NarrowChoice choice = facet.Choices[index]
                ?? throw new ArgumentNullException(nameof(facet), Invariant($"A choice of the facet {facet.Id} is null."));
            ArgumentException.ThrowIfNullOrEmpty(choice.Value, nameof(facet));
            ArgumentException.ThrowIfNullOrWhiteSpace(choice.Label, nameof(facet));
            ArgumentOutOfRangeException.ThrowIfNegative(choice.Count, nameof(facet));

            // Security: only a palette number reaches the chip's data-color attribute (EntryView.PaletteValue).
            if (!DataPalette.IsColor(choice.Color))
            {
                throw new ArgumentOutOfRangeException(nameof(facet), choice.Color,
                    Invariant($"The color of the choice {choice.Value} of the facet {facet.Id} is no data palette color."));
            }

            for (int earlier = 0; earlier < index; earlier++)
            {
                if (string.Equals(facet.Choices[earlier].Value, choice.Value, StringComparison.Ordinal))
                {
                    throw new ArgumentException(Invariant($"The facet {facet.Id} has the choice {choice.Value} twice."), nameof(facet));
                }
            }
        }
    }

    /// <summary>On the first interactive render: loads the storage module, restores the window's stored narrowing, and
    /// raises
    /// <see cref="NarrowChanged"/> once.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task that ends quietly when the window closed meanwhile.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // No module during the prerender (it ends with the request); later renders have restored already.
        if (!firstRender || !RendererInfo.IsInteractive || _Disposed)
        {
            return;
        }

        string? stored = null;
        try
        {
            IJSObjectReference module = await _Js.InvokeAsync<IJSObjectReference>("import", _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                await module.DisposeAsync().ConfigureAwait(true);
                return;
            }

            _Module = module;
            stored = await module.InvokeAsync<string?>("read", PageId).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The window closed while the module loaded: nothing to restore.
            return;
        }
        catch (JSException)
        {
            // The module did not load or answer: restore nothing and store nothing, as with storage the browser
            // refuses.
        }

        // The person may have typed, picked a mode, or pressed a chip while the module loaded; their filter wins over
        // the stored one.
        if (!_CanClear && _Mode == TextMatchMode.Contains)
        {
            NarrowState restored = Restore(stored, Facets, _PatternSize, out string? problem);
            _State = restored;
            _Text = restored.Text;
            _Mode = restored.Mode;
            _Problem = problem;
        }

        await NarrowChanged.InvokeAsync(_State).ConfigureAwait(true);
        StateHasChanged();
    }

    /// <summary>Ends the quiet time, stops following the popovers, and releases the module; ends quietly when the
    /// circuit is gone. A
    /// second call does nothing.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_Disposed)
        {
            return;
        }

        _Disposed = true;
        _Popovers.Changed -= _OnPopovers;
        _EndQuiet();
        try
        {
            if (_Module is { } module)
            {
                await module.DisposeAsync().ConfigureAwait(true);
            }
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone; the browser dropped the module with the page.
        }
    }

    #endregion

    #region Shown chips

    /// <summary>The chips a facet shows: every choice up to <see cref="MaxChoicesShown"/>; over it the pressed choices
    /// and, in the
    /// places left, the highest counts (on equal counts the earlier choice), all in the facet's order.</summary>
    /// <param name="facet">The facet.</param>
    /// <param name="state">The narrowing; its pressed values of the facet always show, also when they alone pass the
    /// cap.</param>
    /// <param name="more">The choices not shown; 0 when every choice shows.</param>
    /// <returns>The shown choices in the facet's order; the facet's own list when nothing is left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="facet"/> or <paramref name="state"/> is
    /// null.</exception>
    /// <remarks>A pressed chip always shows, so the person can release what narrows the list. Cost: nothing for a facet
    /// within the cap;
    /// over it O(<see cref="MaxChoicesShown"/> × choices) comparisons and two arrays of the choices' length per render,
    /// only for that
    /// facet (rejected: sorting by count, which needs a comparer that captures the choices and orders all of them to
    /// show 20).</remarks>
    internal static IReadOnlyList<NarrowChoice> ShownChoices(NarrowFacet facet, NarrowState state, out int more)
    {
        ArgumentNullException.ThrowIfNull(facet);
        ArgumentNullException.ThrowIfNull(state);
        IReadOnlyList<NarrowChoice> choices = facet.Choices;
        if (choices.Count <= MaxChoicesShown)
        {
            more = 0;
            return choices;
        }

        // The pressed choices take their places first, beyond the cap if need be.
        bool[] shown = new bool[choices.Count];
        int taken = 0;
        for (int index = 0; index < choices.Count; index++)
        {
            if (state.Has(facet.Id, choices[index].Value))
            {
                shown[index] = true;
                taken++;
            }
        }

        // Each place left goes to the highest count not shown yet; a strict comparison keeps the earlier of equal
        // counts. Invariant:
        // the facet passes the cap, so more choices are left than places and every place finds one.
        int places = Math.Max(0, MaxChoicesShown - taken);
        for (int place = 0; place < places; place++)
        {
            int best = -1;
            for (int index = 0; index < choices.Count; index++)
            {
                if (!shown[index] && (best < 0 || choices[index].Count > choices[best].Count))
                {
                    best = index;
                }
            }

            shown[best] = true;
            taken++;
        }

        // The shown chips keep the facet's order, so a chip does not jump when its count passes another's.
        NarrowChoice[] kept = new NarrowChoice[taken];
        int next = 0;
        for (int index = 0; index < choices.Count; index++)
        {
            if (shown[index])
            {
                kept[next] = choices[index];
                next++;
            }
        }

        more = choices.Count - taken;
        return kept;
    }

    #endregion

    #region Changes

    /// <summary>Takes a keystroke in the field: the field shows it at once, the list filters after
    /// <see cref="_QuietTime"/> without
    /// another keystroke.</summary>
    /// <param name="args">The input event; its value comes from the browser.</param>
    /// <returns>A task that ends after the quiet time or when it was ended.</returns>
    private async Task _OnTextInputAsync(ChangeEventArgs args)
    {
        // Security: the value comes from the browser. The field's maxlength stops a person at the bound of the mode, so
        // a longer value
        // comes only from a modified client: it is refused (the bar keeps its text and filter), never cut, and never
        // filters. Rejected:
        // cutting it to the bound, which would filter by a text nobody typed. Residual: a pattern within the bound is
        // parsed once per
        // change (linear in its length) and matched in linear time (TextMatcher); a literal text is compared as plain
        // characters.
        string text = args.Value as string ?? string.Empty;
        if (_TextBound is { } bound && text.Length > bound)
        {
            return;
        }

        _Text = text;
        CancellationToken quiet = _StartQuiet();
        try
        {
            await Task.Delay(_QuietTime, quiet).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Another keystroke, a chip, a mode, a clear, or the dispose ended this quiet time; that one decides.
            return;
        }

        await _ApplyAsync(_Current()).ConfigureAwait(true);
    }

    /// <summary>Presses or releases a chip; a text waiting for its quiet time filters with it at once.</summary>
    /// <param name="facet">The chip's facet.</param>
    /// <param name="value">The chip's value.</param>
    /// <returns>A task.</returns>
    private Task _ToggleAsync(NarrowFacet facet, string value)
    {
        _EndQuiet();
        return _ApplyAsync(Toggle(_Current(), facet, value));
    }

    /// <summary>Clears the text and every chip (the clear tool; disabled while nothing is filtered); the mode stays,
    /// since it filters
    /// nothing by itself.</summary>
    /// <returns>A task.</returns>
    private Task _ClearAsync()
    {
        _EndQuiet();
        _Text = string.Empty;
        _Problem = null;
        return _ApplyAsync(_Mode == TextMatchMode.Contains
            ? NarrowState.Empty
            : new NarrowState(string.Empty, NarrowState.Empty.Picked, _Mode, null));
    }

    /// <summary>Opens or closes the mode menu (the mode button).</summary>
    private void _ToggleModeMenu() => _Popovers.Toggle(_ModeMenuId);

    /// <summary>Takes a mode from the mode menu: closes the menu and filters the text in the field by the new mode at
    /// once.</summary>
    /// <param name="mode">The picked mode.</param>
    /// <returns>A task.</returns>
    private Task _PickModeAsync(TextMatchMode mode)
    {
        _Popovers.Close();
        if (mode == _Mode)
        {
            return Task.CompletedTask;
        }

        _EndQuiet();
        _Mode = mode;
        return _ApplyAsync(_Current());
    }

    /// <summary>The filter of the field now: <see cref="_State"/> when the field still holds its text and mode (its
    /// matcher is
    /// reused), else a new state with a matcher built for the field's text and mode.</summary>
    /// <returns>The state; <see cref="_Problem"/> names why its text cannot match, when it cannot.</returns>
    private NarrowState _Current()
    {
        if (string.Equals(_State.Text, _Text, StringComparison.Ordinal) && _State.Mode == _Mode)
        {
            return _State;
        }

        NarrowState next = StateOf(_Text, _State.Picked, _Mode, _PatternSize, out string? problem);
        _Problem = problem;
        return next;
    }

    /// <summary>Shows or folds the text box and the chips on a phone (the Filter tool); on showing, hides the shared
    /// tooltip.</summary>
    /// <returns>A task that ends quietly when the window closed meanwhile or the module did not load.</returns>
    /// <remarks>The press itself showed the tool's tooltip (focus, or a resting pointer) below the tool, where the text
    /// box now opens;
    /// <see cref="_ToggleHooks"/> removes the tip from the tool, and this call hides the one already shown through the
    /// shell's own
    /// hide (<c>hideTip</c> of <c>shell.js</c>, re-exported by <c>NarrowBar.razor.js</c>). A press before the module
    /// loaded leaves
    /// that tip to the shell's usual hide (the pointer leaves, Escape).</remarks>
    private async Task _ToggleOpenAsync()
    {
        _Open = !_Open;
        if (!_Open || _Module is not { } module || _Disposed)
        {
            return;
        }

        try
        {
            await module.InvokeVoidAsync("hideTip").ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone: no tip to hide.
        }
        catch (JSException)
        {
            // The shell's script did not answer: the tip hides with the next pointer move or Escape, as any tip does.
        }
    }

    /// <summary>Takes a new narrowing: stores it for the window and raises <see cref="NarrowChanged"/>.</summary>
    /// <param name="next">The new narrowing.</param>
    /// <returns>A task.</returns>
    private async Task _ApplyAsync(NarrowState next)
    {
        _State = next;
        await _StoreAsync(next).ConfigureAwait(true);
        await NarrowChanged.InvokeAsync(next).ConfigureAwait(true);
    }

    /// <summary>Writes the narrowing to the tab's session storage (removes it for an empty one); does nothing before
    /// the module loaded
    /// and ends quietly when the circuit is gone.</summary>
    /// <param name="state">The narrowing.</param>
    /// <returns>A task.</returns>
    private async Task _StoreAsync(NarrowState state)
    {
        if (_Module is not { } module || _Disposed)
        {
            return;
        }

        try
        {
            await module.InvokeVoidAsync("write", PageId, Serialize(state)).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone: nothing to keep for a reload of a closed window.
        }
    }

    /// <summary>Starts a new quiet time and ends the running one.</summary>
    /// <returns>The token the new quiet time waits on.</returns>
    private CancellationToken _StartQuiet()
    {
        _EndQuiet();
        CancellationTokenSource quiet = new();
        _Quiet = quiet;
        return quiet.Token;
    }

    /// <summary>Ends the running quiet time, if any.</summary>
    private void _EndQuiet()
    {
        if (_Quiet is { } quiet)
        {
            _Quiet = null;
            quiet.Cancel();
            quiet.Dispose();
        }
    }

    #endregion

    #region Narrowing state

    /// <summary>The narrowing after a chip was pressed or released: a pressed value is released; another value is
    /// added, or, in a facet
    /// with <see cref="NarrowFacet.Multiple"/> <see langword="false"/>, replaces the pressed one.</summary>
    /// <param name="state">The narrowing before.</param>
    /// <param name="facet">The chip's facet.</param>
    /// <param name="value">The chip's value.</param>
    /// <returns>A new state; <paramref name="state"/> is unchanged.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cost: copies the map of the facets and the set of the changed facet; a facet left without a pressed
    /// value leaves the
    /// map.</remarks>
    internal static NarrowState Toggle(NarrowState state, NarrowFacet facet, string value)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facet);
        ArgumentNullException.ThrowIfNull(value);
        bool pressed = state.Has(facet.Id, value);

        // A single-choice facet starts from nothing: its new value replaces the old one, a press of the pressed one
        // releases it.
        HashSet<string> values = facet.Multiple && state.Picked.TryGetValue(facet.Id, out IReadOnlySet<string>? before)
            ? new HashSet<string>(before, StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        if (pressed)
        {
            _ = values.Remove(value);
        }
        else
        {
            _ = values.Add(value);
        }

        Dictionary<string, IReadOnlySet<string>> picked = new(state.Picked, StringComparer.Ordinal);
        if (values.Count == 0)
        {
            _ = picked.Remove(facet.Id);
        }
        else
        {
            picked[facet.Id] = values;
        }

        // The text, the mode, and the matcher stay: a chip changes no text, so the pattern is not parsed again.
        return new NarrowState(state.Text, picked, state.Mode, state.Matcher);
    }

    /// <summary>A filter state for a text and mode, with the matcher built once.</summary>
    /// <param name="text">The filter text; empty for none.</param>
    /// <param name="picked">The pressed values per facet id.</param>
    /// <param name="mode">The mode; a defined mode.</param>
    /// <param name="patternSize">The live <c>ui.filterPatternSize</c>; read only in Pattern mode.</param>
    /// <param name="problem">Why the text cannot match (the sentence of <see cref="TextMatcher.TryCreate"/>: an invalid
    /// pattern, an
    /// unsupported construct, a pattern over the limit with its hit sentence, a literal text over
    /// <see cref="MaxTextLength"/>), or null.</param>
    /// <returns>The state; its <see cref="NarrowState.Matcher"/> is null for an empty text and for a text with a
    /// problem, so such a text
    /// hides nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/>, <paramref name="picked"/>, or
    /// <paramref name="patternSize"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    /// <remarks>Cost: nothing for a literal text; one parse and build of a regular expression for a pattern, bounded by
    /// the limit.</remarks>
    internal static NarrowState StateOf(string text, IReadOnlyDictionary<string, IReadOnlySet<string>> picked,
        TextMatchMode mode, Limit patternSize,
        out string? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(patternSize);
        problem = null;
        if (text.Length == 0)
        {
            return new NarrowState(text, picked, mode, null);
        }

        // A text that cannot match filters nothing: a crash or a silently empty list would hide why, the sentence names
        // it.
        return TextMatcher.TryCreate(text, mode, patternSize, out TextMatcher? matcher, out problem)
            ? new NarrowState(text, picked, mode, matcher)
            : new NarrowState(text, picked, mode, null);
    }

    /// <summary>The bound of the filter field in a mode (<see cref="_TextBound"/>).</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="patternSize">The live <c>ui.filterPatternSize</c>.</param>
    /// <returns><see cref="MaxTextLength"/> in the literal modes; in Pattern mode the limit's ceiling plus one, or null
    /// while the limit
    /// is off.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="patternSize"/> is null.</exception>
    internal static long? BoundOf(TextMatchMode mode, Limit patternSize)
    {
        ArgumentNullException.ThrowIfNull(patternSize);
        if (mode != TextMatchMode.Pattern)
        {
            return MaxTextLength;
        }

        // Read once: the comparison and the sum see one value. Off reads as long.MaxValue, so no bound and no overflow.
        long ceiling = patternSize.Ceiling;
        return ceiling == long.MaxValue
            ? null
            : ceiling + 1;
    }

    /// <summary>The agent and stored name of a mode: <c>contains</c>, <c>startsWith</c>, <c>endsWith</c>,
    /// <c>pattern</c>.</summary>
    /// <param name="mode">A defined mode.</param>
    /// <returns>The name; the mode menu's <c>data-mode</c> and the stored <c>match</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    internal static string ModeName(TextMatchMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)TextMatchMode.Pattern, nameof(mode));
        return _ModeNames[(int)mode];
    }

    /// <summary>The word of a mode in the window language.</summary>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>The word, for example <c>Starts with</c>; an undefined mode reads as Contains.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="t"/> is null.</exception>
    internal static string ModeWord(BaseTexts t, TextMatchMode mode)
    {
        ArgumentNullException.ThrowIfNull(t);
        return mode switch
        {
            TextMatchMode.StartsWith => t.FilterStartsWith,
            TextMatchMode.EndsWith => t.FilterEndsWith,
            TextMatchMode.Pattern => t.FilterPattern,
            _ => t.FilterContains,
        };
    }

    /// <summary>The stored form of a filter:
    /// <c>{"text":"plugin","match":"contains","picked":{"type":["error"]}}</c>.</summary>
    /// <param name="state">The filter.</param>
    /// <returns>The JSON, or null for an empty filter in the mode Contains (nothing is stored).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <remarks>
    /// An empty filter in another mode is stored, so a reload keeps the mode the person picked.
    /// Sync: <see cref="Restore"/>
    /// reads this form.</remarks>
    internal static string? Serialize(NarrowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.IsEmpty && state.Mode == TextMatchMode.Contains)
        {
            return null;
        }

        Dictionary<string, string[]?> picked = new(state.Picked.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, IReadOnlySet<string>> facet in state.Picked)
        {
            if (facet.Value.Count > 0)
            {
                picked[facet.Key] = [.. facet.Value];
            }
        }

        return JsonSerializer.Serialize(new StoredNarrowing(state.Text, ModeName(state.Mode), picked), _StoredJson);
    }

    /// <summary>The filter a window stored, kept only where the bar can show it: a facet the bar has, a value the facet
    /// offers (in a
    /// single-choice facet the first such one), a mode the agents know (absent or unknown: Contains), and a text within
    /// the bound of
    /// its mode; the matcher is built once for the kept text and mode.</summary>
    /// <param name="json">The stored text, or null when nothing is stored or the storage is refused.</param>
    /// <param name="facets">The facets of the bar now.</param>
    /// <param name="patternSize">The live <c>ui.filterPatternSize</c>.</param>
    /// <param name="problem">Why the restored text cannot match (<see cref="StateOf"/>), or null.</param>
    /// <returns>The restored filter; <see cref="NarrowState.Empty"/> for null, empty, or unreadable text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="facets"/> or <paramref name="patternSize"/> is
    /// null.</exception>
    /// <remarks>
    /// Security: the stored text is untrusted input. Any script of the page's origin, an extension, or the person's
    /// developer tools can
    /// write the tab's session storage, and an older version may have written another shape. Threats: a value the page
    /// would never
    /// offer reaching its match, a text over the bound of the agent reads, markup in the text, a hostile or huge
    /// pattern, a huge or
    /// deep document. Mitigations: the text is parsed in a try into a fixed private shape
    /// (<see cref="JsonSerializer"/>, no type names,
    /// at most 4 levels deep), facet ids and values the facets do not offer are dropped, an unknown mode reads as
    /// Contains, a literal
    /// text over <see cref="MaxTextLength"/> restores as empty (nothing is cut, so the list never filters by a text
    /// nobody typed), a
    /// pattern goes through the same check as a typed one (the limit <c>ui.filterPatternSize</c> names a longer one,
    /// the linear-time
    /// engine refuses backtracking constructs; such a text hides nothing), and the page renders the text as text.
    /// Rejected: refusing
    /// the whole filter for one unknown value, which would lose the rest when a source is gone. Residual: the size of
    /// the stored text
    /// is bounded only by the circuit's message size, which the browser's read answer must pass; a parse of that size
    /// is cheap.
    /// </remarks>
    internal static NarrowState Restore(string? json, IReadOnlyList<NarrowFacet> facets, Limit patternSize,
        out string? problem)
    {
        ArgumentNullException.ThrowIfNull(facets);
        ArgumentNullException.ThrowIfNull(patternSize);
        problem = null;
        if (string.IsNullOrEmpty(json))
        {
            return NarrowState.Empty;
        }

        StoredNarrowing? stored;
        try
        {
            stored = JsonSerializer.Deserialize<StoredNarrowing>(json, _StoredJson);
        }
        catch (JsonException)
        {
            // Not the stored shape (another version, a hand edit): the window starts without narrowing.
            return NarrowState.Empty;
        }

        if (stored is null)
        {
            return NarrowState.Empty;
        }

        // An older version stored no mode: absent and unknown values read as Contains, as an agent's absent match does.
        TextMatchMode mode = TextMatcher.TryParseMode(stored.Match, out TextMatchMode parsed)
            ? parsed
            : TextMatchMode.Contains;
        string text = stored.Text is { } kept && (mode == TextMatchMode.Pattern || kept.Length <= MaxTextLength)
            ? kept
            : string.Empty;
        Dictionary<string, IReadOnlySet<string>> picked = new(StringComparer.Ordinal);
        foreach (NarrowFacet facet in facets)
        {
            if (stored.Picked is not null && stored.Picked.TryGetValue(facet.Id, out string[]? values)
                && values is not null
                && _Offered(facet, values) is { Count: > 0 } offered)
            {
                picked[facet.Id] = offered;
            }
        }

        return StateOf(text, picked, mode, patternSize, out problem);
    }

    /// <summary>The stored values a facet offers, in a single-choice facet at most the first.</summary>
    /// <param name="facet">The facet.</param>
    /// <param name="values">The stored values of the facet; elements may be null.</param>
    /// <returns>The kept values (possibly none).</returns>
    private static HashSet<string> _Offered(NarrowFacet facet, string[] values)
    {
        HashSet<string> offered = new(StringComparer.Ordinal);
        foreach (string? value in values)
        {
            if (value is null || (!facet.Multiple && offered.Count > 0))
            {
                continue;
            }

            foreach (NarrowChoice choice in facet.Choices)
            {
                if (string.Equals(choice.Value, value, StringComparison.Ordinal))
                {
                    _ = offered.Add(value);
                    break;
                }
            }
        }

        return offered;
    }

    /// <summary>The stored shape of a filter.</summary>
    /// <param name="Text">The text, or null.</param>
    /// <param name="Match">The agent name of the mode (<see cref="ModeName"/>), or null (an older version:
    /// Contains).</param>
    /// <param name="Picked">The pressed values per facet id, or null.</param>
    private sealed record StoredNarrowing(string? Text, string? Match, Dictionary<string, string[]?>? Picked);

    #endregion
}
