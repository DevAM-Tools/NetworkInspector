// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>Shows a JSON text as a structure with folds: one property per line (its name in the name colour, its value
/// in the text
/// colour, numbers, booleans, and null muted), each object and array headed by a fold button that stands first in its
/// line and, while
/// the node is closed, its child count (<c>{3}</c>, <c>[12]</c>); a text that does not parse as JSON shows as the text
/// itself.</summary>
/// <remarks>
/// <para>The outermost levels are open at first (<see cref="OpenDepth"/>) as far as <see cref="InitialLines"/> lines
/// reach: walking the
/// document in its order, an object or array whose shown children no longer fit the budget starts closed, and so does
/// every later
/// one; deeper nodes are closed. A click on a fold button, Enter, or Space folds or unfolds its node; ArrowRight
/// unfolds and ArrowLeft
/// folds; a node a person turned keeps that state whatever the budget decided. The fold state lives in this component
/// and starts over
/// when <see cref="Json"/> or <see cref="OpenDepth"/> changes. A string longer than <see cref="LongString"/> characters
/// shows in a scroll area of its own
/// (up and down only); every other value wraps anywhere, so the structure never scrolls sideways.</para>
/// <para>Security: <see cref="Json"/> is untrusted (command parameters of an agent, plugin text): every name and value
/// renders as
/// text through Razor, never as markup, so <c>&lt;img onerror&gt;</c> shows as characters. The parse refuses a document
/// deeper than
/// <see cref="MaxDepth"/> levels (it then shows as text), so a hostile nesting cannot exhaust the stack of the
/// renderer's recursion.
/// At most <see cref="ShownChildren"/> children of one node render, only open nodes render at all, and the first render
/// opens at most
/// <see cref="InitialLines"/> lines, so a document with 100,000 items, or 500 arrays of 500 items, costs what shows,
/// not what it holds.
/// Rejected: a <c>MarkupString</c> with highlighted HTML, which would turn a hostile text into markup. Residual risk: a
/// document of up
/// to the log's entry size is parsed once per shown value and kept while it shows.</para>
/// <para>Render mode: the host's (interactive server); the prerender shows the open levels, the folds act once the
/// circuit runs. Not
/// thread-safe: the renderer calls it on the window's dispatcher. Sync: README § JsonTree.</para>
/// </remarks>
/// <example><code>
/// &lt;JsonTree Json="@entry.ParametersJson" /&gt;
/// </code></example>
/// <seealso cref="DetailsFields"/>
public sealed partial class JsonTree : IDisposable
{
    #region Parameters and document

    /// <summary>The path of the outermost value.</summary>
    internal const string RootPath = "$";

    /// <summary>The deepest nesting the parse accepts: the depth the command log and every agent read accept
    /// (<c>BaseJson.MaxDepth</c>), so
    /// every stored parameter text that parsed there parses here.</summary>
    /// <remarks>
    /// Sync: <c>BaseJson.MaxDepth</c> of NetworkInspector.BaseApp.Core (internal to the core; the value is repeated).
    /// </remarks>
    internal const int MaxDepth = 64;

    /// <summary>The most children of one object or array that render; a node with more ends with a line that says how
    /// many more
    /// there are.</summary>
    /// <remarks>A display bound, not a limit: the full text stays reachable by Copy, so nothing is lost, and this bound
    /// protects the
    /// window from a document with 100,000 items, whose lines would freeze the renderer. 500 lines fill several screens
    /// of the
    /// panel; nobody reads further by scrolling.</remarks>
    internal const int ShownChildren = 500;

    /// <summary>The longest string that shows inline in its line; a longer one shows in a scroll area of its
    /// own.</summary>
    /// <remarks>A display rule: up to about two lines of the panel read inline; a longer value would push the structure
    /// apart.</remarks>
    internal const int LongString = 200;

    /// <summary>The most lines the levels open at first may render: an object or array whose shown children would take
    /// the first render
    /// past this count starts closed, and so does every one after it in the document.</summary>
    /// <remarks>A display bound, not a limit: every node can still be opened by hand (each bounded by
    /// <see cref="ShownChildren"/>) and
    /// Copy holds the full text, so nothing is lost. It keeps the first render of the details fast: 500 arrays of 500
    /// items would open
    /// 250,000 lines at <see cref="OpenDepth"/> 2. 2,000 lines are several screens of the panel.</remarks>
    internal const int InitialLines = 2_000;

    /// <summary>The JSON text to show. Required; any text: a text that does not parse shows as it is.</summary>
    [Parameter, EditorRequired]
    public string Json { get; set; } = null!;

    /// <summary>How many levels are open at first: 2 opens the outermost value and its children; 0 shows every node
    /// closed. Not
    /// negative.</summary>
    [Parameter]
    public int OpenDepth { get; set; } = 2;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The base texts in the window language now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The parsed document of <see cref="_ParsedText"/>, or null when it does not parse.</summary>
    private JsonDocument? _Document;

    /// <summary>The text <see cref="_Document"/> was parsed from; null before the first parameters.</summary>
    private string? _ParsedText;

    /// <summary>The paths of the nodes a person folded or unfolded: their state is the opposite of their first
    /// state.</summary>
    private readonly HashSet<string> _Toggled = new(StringComparer.Ordinal);

    /// <summary>The paths of the objects and arrays that the levels open at first would open but
    /// <see cref="InitialLines"/> leaves
    /// closed; at most about <see cref="InitialLines"/> paths, because only children of opened nodes are
    /// walked.</summary>
    private readonly HashSet<string> _BudgetClosed = new(StringComparer.Ordinal);

    /// <summary>The <see cref="OpenDepth"/> that <see cref="_BudgetClosed"/> was planned for; -1 before the first
    /// parameters.</summary>
    private int _PlannedDepth = -1;

    /// <summary>Checks the parameters, parses a new text, and plans the first state of the nodes: on a new text the old
    /// document is
    /// disposed; on a new text or a new <see cref="OpenDepth"/> every fold starts over.</summary>
    /// <exception cref="ArgumentNullException"><see cref="Json"/> is missing (a bug of the page).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="OpenDepth"/> is negative.</exception>
    /// <remarks>Cost: one parse of the text per new value and one walk over at most <see cref="InitialLines"/> lines;
    /// the same text and
    /// depth keep their document and plan, so a page that renders again (a refresh of its list) parses and walks
    /// nothing.</remarks>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Json, nameof(Json));
        ArgumentOutOfRangeException.ThrowIfNegative(OpenDepth, nameof(OpenDepth));
        bool sameText = string.Equals(_ParsedText, Json, StringComparison.Ordinal);
        if (sameText && _PlannedDepth == OpenDepth)
        {
            return;
        }

        if (!sameText)
        {
            _Document?.Dispose();
            _Document = TryParse(Json);
            _ParsedText = Json;
        }

        // The first state follows the text and the depth, so the person's folds of the old ones mean nothing any more.
        _Toggled.Clear();
        _BudgetClosed.Clear();
        _PlannedDepth = OpenDepth;
        if (_Document is { } document)
        {
            PlanFirstOpen(document.RootElement, OpenDepth, InitialLines, _BudgetClosed);
        }
    }

    /// <summary>Parses a text as a JSON document of at most <see cref="MaxDepth"/> levels.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The document, which the caller disposes; null when the text is no JSON, is deeper than
    /// <see cref="MaxDepth"/>, or holds
    /// a lone surrogate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    internal static JsonDocument? TryParse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth });
        }
        catch (JsonException)
        {
            // Not JSON, or too deep: the page shows the text as it is.
            return null;
        }
        catch (ArgumentException)
        {
            // A lone surrogate cannot become UTF-8: the text shows as it is.
            return null;
        }
    }

    /// <summary>Disposes the document.</summary>
    public void Dispose()
    {
        _Document?.Dispose();
        _Document = null;
    }

    #endregion

    #region First state

    /// <summary>Decides which objects and arrays the first render leaves closed although the levels open at first would
    /// open them: it
    /// walks the document in the order the render shows it and counts the lines; an object or array whose shown
    /// children (at most
    /// <see cref="ShownChildren"/>, plus the line that says how many more) would take the count past
    /// <paramref name="budget"/> stays
    /// closed, and so does every object or array after it that the depth would open.</summary>
    /// <param name="root">The outermost value; its own line counts as the first line.</param>
    /// <param name="openDepth">The levels open at first; not negative.</param>
    /// <param name="budget">The most lines the first render opens; not negative.</param>
    /// <param name="closed">Receives the paths of the nodes the budget leaves closed (<see cref="ChildPath"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="closed"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="openDepth"/> or <paramref name="budget"/> is
    /// negative.</exception>
    /// <remarks>Cost: walks only the children of the nodes it opens, so at most about <paramref name="budget"/> values;
    /// the recursion is
    /// as deep as the open levels and the document (at most <see cref="MaxDepth"/>). "Every later one" keeps the opened
    /// part one piece
    /// at the top of the document, so the person reads on from where it ends instead of finding small nodes open far
    /// below.</remarks>
    internal static void PlanFirstOpen(JsonElement root, int openDepth, int budget, HashSet<string> closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        ArgumentOutOfRangeException.ThrowIfNegative(openDepth);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        long lines = 1;
        bool spent = false;
        _PlanNode(root, RootPath, 0, openDepth, budget, closed, ref lines, ref spent);
    }

    /// <summary>One step of <see cref="PlanFirstOpen"/>: opens an object or array the depth opens while its shown
    /// children fit the
    /// budget, then walks its shown children; anything else adds nothing (its line was counted with its
    /// parent).</summary>
    /// <param name="element">The value.</param>
    /// <param name="path">Its position path.</param>
    /// <param name="depth">Its level.</param>
    /// <param name="openDepth">The levels open at first.</param>
    /// <param name="budget">The most lines the first render opens.</param>
    /// <param name="closed">Receives the paths the budget leaves closed.</param>
    /// <param name="lines">The lines counted so far: every line of the opened nodes before this one in the
    /// document.</param>
    /// <param name="spent">Whether a node was refused already; then every later node stays closed.</param>
    private static void _PlanNode(JsonElement element, string path, int depth, int openDepth, int budget,
        HashSet<string> closed, ref long lines,
        ref bool spent)
    {
        if (element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array) || depth >= openDepth)
        {
            return;
        }

        // The node's shown children and its "more" line come in one piece: open it whole or leave it closed.
        long count = CountOf(element);
        long needed = Math.Min(count, ShownChildren) + (count > ShownChildren ? 1 : 0);
        if (spent || lines + needed > budget)
        {
            spent = true;
            _ = closed.Add(path);
            return;
        }

        lines += needed;
        int position = 0;
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (position == ShownChildren)
                {
                    break;
                }

                _PlanChild(property.Value, path, position, depth, openDepth, budget, closed, ref lines, ref spent);
                position++;
            }
        }
        else
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (position == ShownChildren)
                {
                    break;
                }

                _PlanChild(item, path, position, depth, openDepth, budget, closed, ref lines, ref spent);
                position++;
            }
        }
    }

    /// <summary>Plans one child of an opened node; a value that cannot open (a scalar, or a node below the open levels)
    /// gets no path.</summary>
    /// <param name="child">The child.</param>
    /// <param name="parentPath">The parent's path.</param>
    /// <param name="position">The child's position among the parent's children.</param>
    /// <param name="parentDepth">The parent's level.</param>
    /// <param name="openDepth">The levels open at first.</param>
    /// <param name="budget">The most lines the first render opens.</param>
    /// <param name="closed">Receives the paths the budget leaves closed.</param>
    /// <param name="lines">The lines counted so far.</param>
    /// <param name="spent">Whether a node was refused already.</param>
    /// <remarks>Perf: the path string is built only for a child that may open, so the walk allocates one string per
    /// container, not per
    /// value.</remarks>
    private static void _PlanChild(JsonElement child, string parentPath, int position, int parentDepth, int openDepth,
        int budget,
        HashSet<string> closed, ref long lines, ref bool spent)
    {
        if (child.ValueKind is (JsonValueKind.Object or JsonValueKind.Array) && parentDepth + 1 < openDepth)
        {
            _PlanNode(child, ChildPath(parentPath, position), parentDepth + 1, openDepth, budget, closed, ref lines,
                ref spent);
        }
    }

    #endregion

    #region Folds

    /// <summary>Whether the node at <paramref name="path"/> is open: its first state (open above
    /// <see cref="OpenDepth"/> unless the
    /// first render's budget left it closed), turned once for each fold a person made.</summary>
    /// <param name="path">The node's position path.</param>
    /// <param name="depth">The node's level: 0 for the outermost value.</param>
    /// <returns>True while open.</returns>
    internal bool IsOpen(string path, int depth) => IsOpenAt(depth, OpenDepth, _BudgetClosed.Contains(path), _Toggled
        .Contains(path));

    /// <summary>Whether a node is open: open at first above <paramref name="openDepth"/> unless the budget closed it,
    /// the other state
    /// once a person turned it.</summary>
    /// <param name="depth">The node's level: 0 for the outermost value.</param>
    /// <param name="openDepth">The levels open at first.</param>
    /// <param name="budgetClosed">Whether <see cref="PlanFirstOpen"/> left the node closed for the first render's line
    /// budget.</param>
    /// <param name="toggled">Whether a person turned the node an odd number of times.</param>
    /// <returns>True while open.</returns>
    internal static bool IsOpenAt(int depth, int openDepth, bool budgetClosed, bool toggled) => (depth < openDepth
        && !budgetClosed) != toggled;

    /// <summary>Whether a key on a fold button turns its node: ArrowRight on a closed node, ArrowLeft on an open
    /// one.</summary>
    /// <param name="key">The key's name, or null.</param>
    /// <param name="open">Whether the node is open now.</param>
    /// <returns>True when the node turns; false for every other key, also for ArrowRight on an open and ArrowLeft on a
    /// closed node.</returns>
    internal static bool KeyTurns(string? key, bool open) =>
        (!open && string.Equals(key, "ArrowRight", StringComparison.Ordinal)) || (open && string.Equals(key, "ArrowLeft", StringComparison
            .Ordinal));

    /// <summary>Folds an open node or unfolds a closed one (the fold button's click, Enter, and Space).</summary>
    /// <param name="path">The node's position path.</param>
    internal void Toggle(string path)
    {
        if (!_Toggled.Remove(path))
        {
            _ = _Toggled.Add(path);
        }
    }

    /// <summary>The arrow keys on a fold button: ArrowRight unfolds a closed node, ArrowLeft folds an open one; every
    /// other key keeps
    /// its own meaning (Enter and Space click the button, Tab moves on).</summary>
    /// <param name="path">The node's position path.</param>
    /// <param name="depth">The node's level.</param>
    /// <param name="args">The key event.</param>
    /// <remarks>The key does not stop the browser's own reaction, so an arrow key also scrolls the panel a line where
    /// it can; a
    /// per-key stop would need a script for every button.</remarks>
    internal void OnFoldKey(string path, int depth, KeyboardEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (KeyTurns(args.Key, IsOpen(path, depth)))
        {
            Toggle(path);
        }
    }

    /// <summary>The position path of a child: the parent's path and the child's position in it.</summary>
    /// <param name="parent">The parent's path.</param>
    /// <param name="position">The child's position among the parent's children, from 0.</param>
    /// <returns>For example <c>$/3/0</c>.</returns>
    /// <remarks>A position, not the property name: a JSON object may repeat a name or hold a name with a slash, and
    /// each node still has
    /// its own fold.</remarks>
    internal static string ChildPath(string parent, int position) => Invariant($"{parent}/{position}");

    #endregion

    #region Lines

    /// <summary>The name of a child: a property name, or an array item's index.</summary>
    /// <param name="Text">The name or the index as text.</param>
    /// <param name="IsIndex">Whether it is an array index (muted) rather than a property name (name colour).</param>
    internal readonly record struct ChildName(string Text, bool IsIndex);

    /// <summary>The name a fold button's label uses.</summary>
    /// <param name="name">The node's name, or null for the outermost value.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <returns>The property name, the index in brackets (<c>[3]</c>), or
    /// <see cref="BaseTexts.JsonRootName"/>.</returns>
    internal static string LabelOf(ChildName? name, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return name switch
        {
            null => t.JsonRootName,
            { IsIndex: true } index => "[" + index.Text + "]",
            { } property => property.Text,
        };
    }

    /// <summary>The child count of an object or array.</summary>
    /// <param name="element">The object or array.</param>
    /// <returns>Its properties or items; 0 for another value.</returns>
    /// <remarks>Cost: read from the document's index, no walk over the children; only for a closed node's summary and
    /// an open node's
    /// last line.</remarks>
    internal static long CountOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Array => element.GetArrayLength(),
        JsonValueKind.Object => element.GetPropertyCount(),
        _ => 0,
    };

    /// <summary>The summary of a closed object or array: its child count in its brackets.</summary>
    /// <param name="element">The object or array.</param>
    /// <returns><c>{3}</c> for an object, <c>[12]</c> for an array.</returns>
    internal static string SummaryOf(JsonElement element)
    {
        string count = DisplayFormat.Count(CountOf(element));
        return element.ValueKind == JsonValueKind.Array
            ? "[" + count + "]"
            : "{" + count + "}";
    }

    #endregion
}
