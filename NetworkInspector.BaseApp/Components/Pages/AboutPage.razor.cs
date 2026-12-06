// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The About page: the program card (version, application and display name, runtime, operating system, start
/// mode, license
/// state with the short hash and a link to the components, plugin counts and each plugin's state, the application's
/// about content),
/// Copy info with a preview of exactly the copied text and the sentence of what is never copied, the application's own
/// license with
/// its text, and the licenses part (<c>id="licenses"</c>, the component list <see cref="LicenseEntries"/> with its
/// filter), which the
/// alias page <c>licenses</c> opens and scrolls to.</summary>
/// <remarks>Declared reachable before acceptance, so an agent's <c>ui.navigate</c> may make it the shared page then
/// (nothing on it
/// runs plugin code); a window shows it only after acceptance, like every page (<c>Shell._ShowPage</c>), so the page
/// keeps no gate
/// state and its license row always reads accepted (<see cref="ProgramInfo.Rows"/>). Render mode: its parent's
/// (Interactive Server in the shell);
/// the prerender shows the page at its top. The copy never holds a secret (see <see cref="ProgramInfo"/>).
/// <para>
/// Sync: the hooks of the About journeys (NetworkInspector.BaseApp.UiTest: AboutPageTests, WelcomeAboutTests,
/// LicenseHooks):
/// about-page, about-rows, copy-preview, copy-program-info, about-license, the part id
/// <c>licenses</c>.</para></remarks>
public partial class AboutPage : IDisposable
{
    #region Parameters and state

    /// <summary>The part id of the components: the element id of their card and the value of
    /// <see cref="AboutPageParameters.Part"/> that scrolls to it.</summary>
    /// <remarks>Sync: <c>PageRegistry.LicensesPart</c> (NetworkInspector.BaseApp.Core, internal) and
    /// <c>PageHost._LicensesPartQuery</c>, which resolve the alias <c>licenses</c> to this part.</remarks>
    internal const string LicensesPart = "licenses";

    /// <summary>The page's parameters from <c>ui.navigate</c> or the address (<c>about?part=licenses</c>); null or a
    /// null part shows
    /// the top of the page.</summary>
    /// <remarks>The page renders every part at once; <see cref="AboutPageParameters.Part"/> <c>licenses</c> scrolls the
    /// components
    /// into view after the render that brought it (<see cref="OnAfterRenderAsync"/>).</remarks>
    [Parameter]
    public AboutPageParameters? Parameters { get; set; }

    /// <summary>The application's identity.</summary>
    [Inject]
    private ApplicationIdentity _Identity { get; set; } = null!;

    /// <summary>The composition (the license gate and its inventory, the plugins).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (start mode, about content).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The window's script calls (copy, scroll to the part).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The page's root element (the scroll to the part searches below it).</summary>
    private ElementReference _Root;

    /// <summary>The rows of the program card.</summary>
    private IReadOnlyList<AboutRow> _Rows = [];

    /// <summary>The license row (it carries the link to the components), found by its key; null when the rows have
    /// none.</summary>
    private AboutRow? _LicenseRow;

    /// <summary>The copy text of <see cref="_Rows"/>: the preview shows it and Copy info writes it, so both are one
    /// string.</summary>
    private string _Copy = string.Empty;

    /// <summary>The application's own license entry (the first of kind <see cref="LicenseEntryKind.Application"/>), or
    /// null when the
    /// inventory has none.</summary>
    private LicenseEntry? _ApplicationLicense;

    /// <summary>The paragraphs of the application's license text (<see cref="LicenseTextLayout.Paragraphs"/>); empty
    /// without one.</summary>
    private IReadOnlyList<string> _LicenseParagraphs = [];

    /// <summary>The parameters the page last scrolled for; the same parameters again (a refresh, the shared page
    /// catching up with a
    /// deep link) do not scroll a second time, so the page never jumps while a person reads.</summary>
    private AboutPageParameters? _ScrolledFor;

    /// <summary>The coalescer of plugin events.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    #endregion

    #region Reading

    /// <summary>Reads the rows, the copy text, and the application's license for this render.</summary>
    protected override void OnParametersSet() => _Read();

    /// <summary>Reads the rows and their copy text, and the application's license once (the inventory never changes in
    /// a run).</summary>
    private void _Read()
    {
        IReadOnlyList<PluginRow>? pluginRows = _Composition.PluginsEnabled
            ? _Composition.Plugins.Rows()
            : null;
        _Rows = ProgramInfo.Rows(_T, _Identity, _Web.Mode, _Composition.Licenses, pluginRows);
        _LicenseRow = ProgramInfo.Find(_Rows, ProgramInfo.LicenseKey);
        _Copy = ProgramInfo.Build(_Rows);
        if (_ApplicationLicense is null && FirstApplicationEntry(_Composition.Licenses.Inventory
            .Entries) is { } application)
        {
            _ApplicationLicense = application;
            _LicenseParagraphs = LicenseTextLayout.Paragraphs(application.Text);
        }
    }

    /// <summary>The application's own license: the first inventory entry of kind
    /// <see cref="LicenseEntryKind.Application"/>.</summary>
    /// <param name="entries">The inventory entries.</param>
    /// <returns>The entry, or null when the inventory has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    internal static LicenseEntry? FirstApplicationEntry(IReadOnlyList<LicenseEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (LicenseEntry entry in entries)
        {
            if (entry.Kind == LicenseEntryKind.Application)
            {
                return entry;
            }
        }

        return null;
    }

    #endregion

    #region Following the plugins and the part

    /// <summary>Follows the plugins after the first interactive render, and scrolls to the components when the
    /// parameters name their part and differ from those of the last scroll.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Refresh is null)
        {
            _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(() =>
            {
                _Read();
                StateHasChanged();
            }), 10, _Session, _Composition.Messages);
            _Composition.Plugins.Changed += _OnSourceChanged;
        }

        // Value equality of the record: a new instance with the same part (each refresh of the page host builds one) is
        // no new request.
        if (Parameters is { Part: LicensesPart } parameters && parameters != _ScrolledFor)
        {
            _ScrolledFor = parameters;
            await _Script.ScrollToPartAsync(_Root, LicensesPart).ConfigureAwait(true);
        }
    }

    /// <summary>Opens About at its licenses part in every window (through the alias page <c>licenses</c>) and scrolls
    /// this window
    /// there, also when About already shows that part (the shared page does not change then, so nothing else would
    /// scroll).</summary>
    /// <returns>A task.</returns>
    private async Task _OpenLicensesAsync()
    {
        _ = await _Commands.RunAsync("ui.navigate", "{\"page\":\"licenses\"}").ConfigureAwait(true);
        await _Script.ScrollToPartAsync(_Root, LicensesPart).ConfigureAwait(true);
    }

    /// <summary>A plugin event (any thread).</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    #endregion

    #region Copy info

    /// <summary>Copies the program information, exactly the preview's text; a toast says whether it worked.</summary>
    /// <returns>A task.</returns>
    private async Task _CopyAsync()
    {
        bool copied = await _Script.CopyTextAsync(_Copy).ConfigureAwait(true);
        if (copied)
        {
            _Toasts.Show(_T.Copied, ToastKind.Success);
            return;
        }

        _Toasts.Show(_T.CopyRefused, ToastKind.Warning);
    }

    #endregion

    #region Dispose

    /// <summary>Stops the subscriptions.</summary>
    public void Dispose()
    {
        _Composition.Plugins.Changed -= _OnSourceChanged;
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
