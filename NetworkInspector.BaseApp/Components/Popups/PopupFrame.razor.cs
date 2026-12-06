// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Popups;

/// <summary>Where a <see cref="PopupFrame"/> shows: over a page's area, over the whole window, or over one widget. Not
/// meant for
/// direct use: the popup layers and the widget frame choose it.</summary>
/// <remarks>Public only because a Razor component's parameter type must be as visible as the component.</remarks>
public enum PopupScope
{
    /// <summary>A page popup in the page layer: modal over the page's area, with a focus trap.</summary>
    Page,

    /// <summary>An application-wide gate in the window layer: modal over the whole window, with a focus trap.</summary>
    Window,

    /// <summary>A widget popup inside its widget's frame: blocks that widget only, so it traps no focus (the rest of
    /// the page stays
    /// usable) and handles Escape itself while focus is inside it.</summary>
    Widget,
}

/// <summary>The frame of one open popup: title, close button, the trail of its page's stack (top frame, two popups or
/// more), and the
/// registered view with its typed parameters. Only the top frame is operable; a lower one stays visible, dimmed, and
/// inert, so its
/// typed text survives; a frame of another page stays rendered but hidden. A dialog (the confirm, the close question,
/// an option form) is a card
/// from the tablet band (744 layout px); inside a widget every popup is a card. Not meant for direct use: the popup
/// layer and the widget
/// frame render it.</summary>
/// <remarks>A page or window frame that becomes the operable top traps focus (the element that had focus is the return
/// target);
/// when it leaves, focus returns there, or to the page area; when its page is no longer shown it gives its trap up and
/// traps again
/// on return; Escape inside the top frame runs its view's cancel request through the window's callbacks. A widget frame
/// (<see cref="PopupScope.Widget"/>) traps nothing and is not modal; Escape inside it runs its cancel request and goes
/// no further.</remarks>
/// <seealso cref="PopupTrail"/>
public partial class PopupFrame : IDisposable
{
    /// <summary>The next title id of this process (unique per document is enough).</summary>
    private static long _NextId;

    /// <summary>The title id.</summary>
    private readonly string _TitleId = Invariant($"ni-popup-title-{Interlocked.Increment(ref _NextId)}");

    /// <summary>The open popup.</summary>
    [Parameter, EditorRequired]
    public OpenPopup Popup { get; set; } = null!;

    /// <summary>Whether this is the top popup (the operable one).</summary>
    [Parameter]
    public bool Top { get; set; }

    /// <summary>Whether the frame waits hidden: its page is not the shown page.</summary>
    [Parameter]
    public bool Hidden { get; set; }

    /// <summary>The titles of the visible popups of this layer up to this one, bottom first; the top frame shows them
    /// as its trail
    /// when there are two or more (an empty list for the other frames).</summary>
    [Parameter]
    public IReadOnlyList<string> Trail { get; set; } = [];

    /// <summary>Where the frame shows; a widget frame traps no focus and handles Escape itself.</summary>
    [Parameter]
    public PopupScope Scope { get; set; } = PopupScope.Page;

    /// <summary>The composition (types and texts).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (the views).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>Opens popups from views.</summary>
    [Inject]
    private PopupLauncher _Launcher { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's callbacks (the top popup's Escape).</summary>
    [CascadingParameter]
    private ShellCallbacks? _Callbacks { get; set; }

    /// <summary>The window's appearance (language of the title).</summary>
    [CascadingParameter]
    private ShellView? _ViewState { get; set; }

    /// <summary>The frame element.</summary>
    private ElementReference _Element;

    /// <summary>The view instance.</summary>
    private DynamicComponent? _Dynamic;

    /// <summary>The registered view, or null.</summary>
    private PopupViewEntry? _View;

    /// <summary>The view's parameters.</summary>
    private Dictionary<string, object?> _Parameters = [];

    /// <summary>The cascaded frame context.</summary>
    private PopupFrameContext _Context = null!;

    /// <summary>Why no view shows, or null.</summary>
    private string? _Problem;

    /// <summary>The owner of the popup type (a plugin's UI name or the application), the source of the Error of a
    /// failed view.</summary>
    private string _Owner = WebMessages.Source;

    /// <summary>The cancel request this frame hands to the callbacks while top.</summary>
    private Func<ValueTask>? _Cancel;

    /// <summary>Whether the focus trap of this frame ran.</summary>
    private bool _Trapped;

    /// <summary>The id the parameters were read for.</summary>
    private long _ReadFor = -1;

    /// <summary>The title: a confirm's or the close question's own, a file browser's for its setting, else the type's
    /// in the window language (the
    /// trail's names, one home).</summary>
    private string _Title => PopupTitles.Of(Popup, _Parameters.GetValueOrDefault("Parameters"), _Composition, _ViewState?.Language
        ?? "en");

    /// <summary>Whether this frame is the operable one: the top and shown.</summary>
    private bool _Operable => Top && !Hidden;

    /// <summary>Whether the frame is a widget popup inside its widget's frame.</summary>
    private bool _InWidget => Scope == PopupScope.Widget;

    /// <summary>Whether the frame is a card: inside a widget always (the widget sheet sizes it to the frame), else from
    /// the tablet band (744 layout px) for the
    /// confirm, the close question, and option forms (dialogs a person reads and answers; a card scrolls inside when it
    /// is higher than
    /// its layer); every other page or window popup fills its layer.</summary>
    private bool _IsCard => _InWidget || string.Equals(Popup.TypeId, BasePopups.Confirm.Id, StringComparison.Ordinal)
        || string.Equals(Popup.TypeId, BasePopups.CloseQuestion.Id, StringComparison.Ordinal) || _View
            ?.Form is not null;

    /// <summary>The keydown handler of a widget frame (Escape), or none for a page or window frame, whose Escape the
    /// window's focus
    /// trap handles (an empty callback renders no handler).</summary>
    /// <remarks>Perf: a handler sends every keydown inside the frame to the server, so only a widget frame has one; a
    /// page or window
    /// frame lets the window script decide in the browser.</remarks>
    private EventCallback<KeyboardEventArgs> _KeyDown => _InWidget
        ? EventCallback.Factory.Create<KeyboardEventArgs>(this, _OnKeyDownAsync)
        : default;

    /// <summary>Reads the parameters once per popup id; hands the cancel request to the callbacks while operable (not
    /// for a widget
    /// frame: the window's Escape belongs to its page and window popups).</summary>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Popup);
        ArgumentNullException.ThrowIfNull(Trail);
        if (_ReadFor != Popup.Id.Value)
        {
            _ReadFor = Popup.Id.Value;
            _Context = new PopupFrameContext(Popup.Id, _Commands, _Launcher);
            _Read();
        }

        _Cancel ??= () => new ValueTask(_CancelRequestedAsync());
        if (_Callbacks is null || _InWidget)
        {
            return;
        }

        if (_Operable)
        {
            _Callbacks.CancelTopPopup = _Cancel;
        }
        else if (ReferenceEquals(_Callbacks.CancelTopPopup, _Cancel))
        {
            _Callbacks.CancelTopPopup = null;
        }
    }

    /// <summary>Traps focus when the frame becomes the operable top; gives the trap up while hidden (a hidden trap
    /// would hold Tab on
    /// the other page), so it traps again when its page shows.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // A widget popup blocks its widget only: a trap would hold Tab inside it and stop the rest of the page.
        if (!RendererInfo.IsInteractive || _InWidget)
        {
            return;
        }

        if (Hidden && _Trapped)
        {
            _Trapped = false;
            await _Script.PopFocusAsync(_Element).ConfigureAwait(true);
            return;
        }

        if (_Operable && !_Trapped)
        {
            _Trapped = true;
            await _Script.PushFocusAsync(_Element).ConfigureAwait(true);
        }
    }

    /// <summary>Resolves the view and reads the parameters with the strict options.</summary>
    private void _Read()
    {
        _View = null;
        _Parameters = [];
        if (!_Composition.Popups.Registry.TryGet(Popup.TypeId, out PopupType? type) || !_Web.Popups.TryGet(Popup.TypeId,
            out PopupViewEntry? view))
        {
            _Problem = Invariant($"Popup type {Popup.TypeId} has no view in this window.");
            return;
        }

        try
        {
            object? parameters = JsonSerializer.Deserialize(Popup.ParametersJson, type.ParametersType, BaseJson
                .Options);
            _Parameters["Parameters"] = parameters;
            if (view.Form is { } form)
            {
                _Parameters["Form"] = form;
            }

            _View = view;
            _Owner = type.Owner;
            _Problem = null;
        }
        catch (JsonException exception)
        {
            _Problem = Invariant($"The parameters of popup {Popup.TypeId} cannot be read: {exception.Message}");
        }
    }

    /// <summary>Escape or the close button: the view's cancel request (an option form may ask first).</summary>
    /// <returns>A task.</returns>
    private Task _CancelRequestedAsync() => _Dynamic?.Instance is IPopupCancel view
        ? view.CancelRequestedAsync()
        : _Context.CancelAsync();

    /// <summary>Escape inside a widget frame: its view's cancel request; every other key changes nothing.</summary>
    /// <param name="args">The key.</param>
    /// <returns>A task.</returns>
    private Task _OnKeyDownAsync(KeyboardEventArgs args) => string.Equals(args.Key, "Escape", StringComparison.Ordinal)
        ? _CancelRequestedAsync()
        : Task.CompletedTask;

    /// <summary>Clears the cancel request; the popup layer releases the focus trap after the render that removed this
    /// frame.</summary>
    public void Dispose()
    {
        if (_Callbacks is not null && ReferenceEquals(_Callbacks.CancelTopPopup, _Cancel))
        {
            _Callbacks.CancelTopPopup = null;
        }

        // The focus trap is released by the popup layer after the render that removed this frame.
        GC.SuppressFinalize(this);
    }
}

/// <summary>The title of an open popup in a window language: the own title of a confirm or the close question, the head
/// of a file browser for a setting
/// (<see cref="FileBrowser.SettingTitle"/>), else its type's title, else the type id (a type without registration). One
/// home for the
/// frame's header and the trail's names. Stateless; thread-safe.</summary>
internal static class PopupTitles
{
    /// <summary>The title of a popup.</summary>
    /// <param name="popup">The open popup.</param>
    /// <param name="parameters">Its parameters as the frame read them, or null to read a confirm's title from the
    /// JSON.</param>
    /// <param name="composition">The composition (types and texts).</param>
    /// <param name="language">The window language.</param>
    /// <returns>The title; never empty for a registered type.</returns>
    /// <remarks>Cost: a confirm, a close question, or a file browser without read parameters costs one JSON read of its
    /// parameters; the layer calls this
    /// per stack change for the visible entries only.</remarks>
    internal static string Of(OpenPopup popup, object? parameters, CoreComposition composition, string language)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(composition);
        if (parameters is ConfirmParameters confirm)
        {
            return confirm.Title;
        }

        if (parameters is CloseQuestionParameters close)
        {
            return close.Title;
        }

        // A confirm and the close question name what they ask in their own title, which only their parameters carry.
        if (parameters is null && _OwnTitle(popup) is { } own)
        {
            return own;
        }

        // A file browser that serves a setting names the setting in its head (one home: FileBrowser.SettingTitle).
        FileBrowserParameters? browser = parameters as FileBrowserParameters;
        if (browser is null && parameters is null && string.Equals(popup.TypeId, BasePopups.FileBrowser.Id,
            StringComparison.Ordinal))
        {
            browser = _FileBrowserParameters(popup.ParametersJson);
        }

        if (browser is not null && FileBrowser.SettingTitle(browser, composition.Texts.Get<BaseTexts>(
            language)) is { } forSetting)
        {
            return forSetting;
        }

        return composition.Popups.Registry.TryGet(popup.TypeId, out PopupType? type)
            ? type.Title.Resolve(composition.Texts, language)
            : popup.TypeId;
    }

    /// <summary>The own title of a confirm or a close question read from its parameters JSON, or null for another type
    /// and for
    /// parameters that do not read (the type title is shown instead).</summary>
    /// <param name="popup">The open popup.</param>
    /// <returns>The title, or null.</returns>
    private static string? _OwnTitle(OpenPopup popup)
    {
        try
        {
            if (string.Equals(popup.TypeId, BasePopups.Confirm.Id, StringComparison.Ordinal))
            {
                return JsonSerializer.Deserialize<ConfirmParameters>(popup.ParametersJson, BaseJson.Options)?.Title;
            }

            return string.Equals(popup.TypeId, BasePopups.CloseQuestion.Id, StringComparison.Ordinal)
                ? JsonSerializer.Deserialize<CloseQuestionParameters>(popup.ParametersJson, BaseJson.Options)?.Title
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The parameters of a file browser read from its JSON, or null when they do not read (the type title is
    /// shown instead).</summary>
    /// <param name="json">The parameters JSON.</param>
    /// <returns>The parameters, or null.</returns>
    private static FileBrowserParameters? _FileBrowserParameters(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<FileBrowserParameters>(json, BaseJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>The text of a popup trail: the names of a page's stacked popups joined by <c> › </c>, bottom first.
/// Stateless; thread-safe.</summary>
internal static class PopupTrail
{
    /// <summary>The most names the trail shows; a longer stack shows <c>…</c> and the last <see cref="_MaxShown"/> - 1
    /// names. A display
    /// rule: the trail is one line in the popup's header area.</summary>
    private const int _MaxShown = 4;

    /// <summary>The separator between two names.</summary>
    private const string _Separator = " › ";

    /// <summary>The shown text and the tooltip of a trail.</summary>
    /// <param name="titles">The names, bottom first; two or more for a trail.</param>
    /// <returns>The text (at most four names, else <c>…</c> and the last three) and the full list for the
    /// tooltip.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="titles"/> is null.</exception>
    internal static (string Text, string Tip) Format(IReadOnlyList<string> titles)
    {
        ArgumentNullException.ThrowIfNull(titles);
        string all = string.Join(_Separator, titles);
        if (titles.Count <= _MaxShown)
        {
            return (all, all);
        }

        string tail = string.Join(_Separator, titles.Skip(titles.Count - (_MaxShown - 1)));
        return ("…" + _Separator + tail, all);
    }
}
