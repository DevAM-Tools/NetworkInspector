// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The preferred side of a popover relative to its trigger; the popover flips to the other side when the
/// preferred one lacks
/// room in the window.</summary>
public enum PopoverPlacement : byte
{
    /// <summary>Below the trigger when it fits (page tools in the top row).</summary>
    Below,

    /// <summary>Above the trigger when it fits (a trigger near the bottom of the window).</summary>
    Above,
}

/// <summary>The kind of a toast; it sets the class <c>ni-toast-&lt;kind&gt;</c>.</summary>
public enum ToastKind : byte
{
    /// <summary>Neutral information.</summary>
    Info,

    /// <summary>Something worked.</summary>
    Success,

    /// <summary>Something needs attention.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}

/// <summary>The one way to open a popover in a window: at most one popover is open per window.</summary>
/// <remarks>Scoped (one per window); used on the circuit's dispatcher only. The rule "one open popover per window" has
/// its one
/// home in the window's session, which this service wraps.</remarks>
public sealed class PopoverService
{
    /// <summary>The window's view state.</summary>
    private readonly ShellSession _Session;

    /// <summary>Creates the service of one window.</summary>
    /// <param name="session">The window's view state.</param>
    internal PopoverService(ShellSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _Session = session;
        _Session.Changed += () => Changed?.Invoke();
    }

    /// <summary>Raised after any change of the window's view state.</summary>
    public event Action? Changed;

    /// <summary>Whether the popover <paramref name="id"/> is open.</summary>
    /// <param name="id">The popover id.</param>
    /// <returns><see langword="true"/> when open.</returns>
    public bool IsOpen(string id) => string.Equals(_Session.OpenPopover, id, StringComparison.Ordinal);

    /// <summary>Opens <paramref name="id"/> and closes any other; the open one closes.</summary>
    /// <param name="id">The popover id.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is null or empty.</exception>
    public void Toggle(string id) => _Session.TogglePopover(id);

    /// <summary>Closes the open popover.</summary>
    public void Close() => _Session.ClosePopover();
}

/// <summary>Shows a short message in the calling window only; a newer toast replaces the shown one.</summary>
/// <remarks>Scoped (one per window); call on the circuit's dispatcher after the first interactive render.</remarks>
public sealed class ToastService
{
    /// <summary>The window's script calls.</summary>
    private readonly ShellScript _Script;

    /// <summary>Creates the service of one window.</summary>
    /// <param name="script">The window's script calls.</param>
    internal ToastService(ShellScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        _Script = script;
    }

    /// <summary>Shows <paramref name="text"/> for <c>--toast-time</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="kind">The kind.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public void Show(string text, ToastKind kind)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Fire and observe: the script call ends quietly when the circuit is gone; the toast is a convenience, never a
        // result.
        _ = _ShowAsync(text, kind);
    }

    /// <summary>Awaits the script call.</summary>
    /// <param name="text">The text.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>A task.</returns>
    private async Task _ShowAsync(string text, ToastKind kind) => await _Script.ShowToastAsync(text, kind)
        .ConfigureAwait(true);
}

/// <summary>One entry of a context menu.</summary>
/// <param name="Label">Text of the entry.</param>
/// <param name="CommandName">Command the entry runs with origin Ui; null for a local action or a submenu.</param>
/// <param name="ParametersJson">Parameters of the command as JSON; null means <c>{}</c>.</param>
/// <param name="Target">Target instance <c>kind:instance</c> of the command, or null.</param>
/// <param name="Local">A window-local action (for example Copy); runs instead of a command.</param>
/// <param name="DisabledReason">Shown as tooltip; the entry is disabled when set.</param>
/// <param name="Children">Submenu entries; the entry opens them instead of running. From the tablet band (744 layout
/// px) they fly out to the side (flipped
/// at the window edge); below the tablet band (744 layout px) they show inline, indented.</param>
/// <remarks>The parts below are optional. An entry is one of four forms, in this order: a header line
/// (<see cref="IsHeader"/>), a
/// text block (<see cref="TextBlock"/>), a submenu (<see cref="Children"/>), or an item. A header line and a text block
/// are no menu
/// items: the arrow keys skip them and they run nothing. Sync: ContextMenu.razor (the forms and their classes) and
/// Styles/overlays.css § Context menu.</remarks>
/// <example><code>
/// new ContextMenuEntry(LocalText.Of&lt;BaseTexts&gt;(t =&gt; t.RowHeader(7))) { IsHeader = true },
/// new ContextMenuEntry(copy, Children: [new ContextMenuEntry(text, Local: CopyAsync) { Detail = "12 ch", Tooltip =
/// rowText }])
/// { Icon = Icons.Copy },
/// </code></example>
public sealed record ContextMenuEntry(LocalText Label, string? CommandName = null, string? ParametersJson = null,
    string? Target = null, Func<ValueTask>? Local = null, LocalText? DisabledReason = null,
    IReadOnlyList<ContextMenuEntry>? Children = null)
{
    /// <summary>The icon before the label (a name of <c>Icons</c> or an application icon; an unknown name draws the
    /// neutral icon), or
    /// null for none.</summary>
    public string? Icon { get; init; }

    /// <summary>A short muted text at the end of the entry, already in the window language (for example <c>12 ch</c>),
    /// or null.</summary>
    public string? Detail { get; init; }

    /// <summary>The tooltip of an enabled entry, or null; a disabled entry shows <see cref="DisabledReason"/> instead.
    /// The tooltip
    /// layer bounds what shows, as for every tooltip.</summary>
    public LocalText? Tooltip { get; init; }

    /// <summary>Whether the entry is the header line that names what the menu is about (its <see cref="Label"/>); no
    /// menu item.</summary>
    public bool IsHeader { get; init; }

    /// <summary>A block of text that wraps within the menu width (line feeds kept), for a long value the menu is about;
    /// no menu item.
    /// Null for every other form.</summary>
    public string? TextBlock { get; init; }

    /// <summary>Whether the base built the entry from an action: a run that succeeds shows a toast that names the
    /// result.</summary>
    internal bool IsAction { get; init; }
}

/// <summary>The open context menu of a window: its entries and where it opened.</summary>
/// <param name="Entries">The entries.</param>
/// <param name="ClientX">Client x.</param>
/// <param name="ClientY">Client y.</param>
/// <param name="ReturnFocusId">The id of the element focus returns to, or empty.</param>
internal sealed record OpenContextMenu(IReadOnlyList<ContextMenuEntry> Entries, double ClientX, double ClientY,
    string ReturnFocusId);

/// <summary>The context menus of one window: views register entries per <c>data-ctx</c> key or a subject the element
/// stands for, or
/// open computed entries.</summary>
/// <remarks>Scoped (one per window); used on the circuit's dispatcher only.
/// Security: the browser names a menu only by its <c>data-ctx</c> key; the subject behind a key is the one this window
/// registered
/// itself, so a forged key opens nothing and a browser can never name a subject. Threat: a page that let the browser
/// send
/// <c>counter:99</c> or a 1 MiB value would hand it to an action. Rejected: subjects in <c>data-*</c> attributes read
/// back from the
/// browser. Residual risk: none beyond the command pipeline's own checks, which every action's command
/// passes.</remarks>
public sealed class ContextMenuService
{
    /// <summary>The prefix of the keys of registered subjects; a view's own keys may not start with it.</summary>
    private const string _SubjectPrefix = "subject-";

    /// <summary>The entry factories by key.</summary>
    private readonly Dictionary<string, Func<IReadOnlyList<ContextMenuEntry>>> _Keys = new(StringComparer.Ordinal);

    /// <summary>The actions of the run, or null for a service without actions (tests).</summary>
    private readonly ActionRegistry? _Actions;

    /// <summary>The number of the next subject key.</summary>
    private long _NextSubject;

    /// <summary>Creates the service of one window.</summary>
    /// <param name="actions">The actions of the run, or null for none.</param>
    internal ContextMenuService(ActionRegistry? actions = null) => _Actions = actions;

    /// <summary>Registers the subject an element stands for and returns the key for its <c>data-ctx</c>: its menu,
    /// built when it opens,
    /// holds the owner's entries, then the application's actions for the subject's kind, then one submenu per plugin
    /// (named after the
    /// plugin, in load order) with that plugin's actions. Each registration has a key of its own, so two owners of one
    /// subject (a list row
    /// and a widget header) never remove each other's menu; an owner that registers again on each render passes back
    /// its key.</summary>
    /// <param name="subject">The subject, for example <c>counter:1</c>.</param>
    /// <param name="ownerEntries">The owner's entries, or null for none.</param>
    /// <param name="key">The key an earlier call of the same owner answered, to update that registration in place; null
    /// for a new one.
    /// A key this window does not hold gets a new key.</param>
    /// <returns>The key, generated by this window (never derived from the subject's text); remove it with
    /// <see cref="Unregister"/>.</returns>
    /// <exception cref="ArgumentException">The subject's kind or value is null.</exception>
    /// <remarks>An undeclared kind shows the owner's entries only and writes one Warning per kind and run (the action
    /// registry's rule).
    /// A disabled action shows its reason in the window language; one whose check throws is left out with one
    /// Error.</remarks>
    /// <example><code>
    /// // &lt;li data-ctx="@_key"&gt;
    /// _key = menus.RegisterSubject(new Subject("counter", "1"), () => [copyEntry], _key);
    /// </code></example>
    public string RegisterSubject(Subject subject, Func<IReadOnlyList<ContextMenuEntry>>? ownerEntries, string? key =
        null)
    {
        if (subject.Kind is null || subject.Value is null)
        {
            throw new ArgumentException("A subject needs a kind and a value.", nameof(subject));
        }

        if (key is null || !key.StartsWith(_SubjectPrefix, StringComparison.Ordinal) || !_Keys.ContainsKey(key))
        {
            key = Invariant($"{_SubjectPrefix}{++_NextSubject}");
        }

        _Keys[key] = () => SubjectEntries(subject, ownerEntries?.Invoke() ?? []);
        return key;
    }

    /// <summary>The menu of a subject: the owner's entries, the application's actions, one submenu per plugin with its
    /// actions.</summary>
    /// <param name="subject">The subject.</param>
    /// <param name="owner">The owner's entries.</param>
    /// <returns>The entries; empty when neither the owner nor an action offers one (the menu then does not
    /// open).</returns>
    internal IReadOnlyList<ContextMenuEntry> SubjectEntries(Subject subject, IReadOnlyList<ContextMenuEntry> owner)
    {
        IReadOnlyList<SubjectAction> actions = _Actions?.ForSubject(subject) ?? [];
        List<ContextMenuEntry> entries = [.. owner];

        // The application's (and the base's) actions at the top level, in their order.
        foreach (SubjectAction action in actions)
        {
            if (action.PluginUiName is null)
            {
                entries.Add(ToEntry(action));
            }
        }

        // One submenu per plugin, named after it, in load order (the order of the actions); a plugin without actions
        // shows none.
        List<(string Plugin, List<ContextMenuEntry> Children)> plugins = [];
        foreach (SubjectAction action in actions)
        {
            if (action.PluginUiName is not { } plugin)
            {
                continue;
            }

            int index = plugins.FindIndex(group => string.Equals(group.Plugin, plugin, StringComparison.Ordinal));
            if (index < 0)
            {
                plugins.Add((plugin, []));
                index = plugins.Count - 1;
            }

            plugins[index].Children.Add(ToEntry(action));
        }

        foreach ((string plugin, List<ContextMenuEntry> children) in plugins)
        {
            entries.Add(new ContextMenuEntry(LocalText.Fixed(plugin), Children: children) { Icon = Icons.Plugins });
        }

        return entries;
    }

    /// <summary>The menu entry of an evaluated action: its label, icon, and tooltip; its command with the parameters
    /// and target the base
    /// built from the registered subject; disabled with its reason.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The entry.</returns>
    internal static ContextMenuEntry ToEntry(SubjectAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new ContextMenuEntry(action.Definition.Label, action.Definition.CommandName, action.Parameters, action
            .Target,
            DisabledReason: action.State.Enabled
                ? null
                : action.State.Reason)
        {
            Icon = action.Definition.Icon,
            Tooltip = action.Definition.Tooltip,
            IsAction = true,
        };
    }

    /// <summary>The open menu, or null.</summary>
    internal OpenContextMenu? Current { get; private set; }

    /// <summary>Raised after the menu opened or closed.</summary>
    internal event Action? Changed;

    /// <summary>Registers the entries of elements with <c>data-ctx="<paramref name="key"/>"</c>; a second registration
    /// replaces
    /// the first.</summary>
    /// <param name="key">The key, 1 to 128 characters.</param>
    /// <param name="entries">Computes the entries when the menu opens.</param>
    /// <exception cref="ArgumentException">The key is empty or longer than 128 characters.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    public void Register(string key, Func<IReadOnlyList<ContextMenuEntry>> entries)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, 128, nameof(key));
        ArgumentNullException.ThrowIfNull(entries);
        if (key.StartsWith(_SubjectPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException(Invariant($"The key {key} starts with {_SubjectPrefix}, which the keys of subjects use."), nameof(key));
        }

        _Keys[key] = entries;
    }

    /// <summary>Removes the registration of a key or a subject's key; nothing when it is not registered.</summary>
    /// <param name="key">The key.</param>
    public void Unregister(string key) => _Keys.Remove(key ?? string.Empty);

    /// <summary>Opens a menu of computed entries at client coordinates.</summary>
    /// <param name="entries">The entries; an empty list opens nothing.</param>
    /// <param name="clientX">Client x.</param>
    /// <param name="clientY">Client y.</param>
    /// <param name="returnFocusId">The id of the element focus returns to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    public void Open(IReadOnlyList<ContextMenuEntry> entries, double clientX, double clientY, string returnFocusId)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0 || !double.IsFinite(clientX) || !double.IsFinite(clientY))
        {
            return;
        }

        Current = new OpenContextMenu(entries, clientX, clientY, returnFocusId ?? string.Empty);
        Changed?.Invoke();
    }

    /// <summary>Opens the menu of a registered key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="clientX">Client x.</param>
    /// <param name="clientY">Client y.</param>
    /// <param name="returnFocusId">The id of the element focus returns to.</param>
    /// <returns><see langword="false"/> for an unknown key.</returns>
    internal bool TryOpenKey(string key, double clientX, double clientY, string returnFocusId)
    {
        if (!_Keys.TryGetValue(key, out Func<IReadOnlyList<ContextMenuEntry>>? entries))
        {
            return false;
        }

        Open(entries(), clientX, clientY, returnFocusId);
        return true;
    }

    /// <summary>Closes the open menu; nothing when none is open.</summary>
    internal void Close()
    {
        if (Current is null)
        {
            return;
        }

        Current = null;
        Changed?.Invoke();
    }
}
