// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>Shows the open page of a window: its component with its typed parameters inside an error boundary,
/// following the shared
/// open page; a deep link (<c>/counter?instance=2</c>) becomes <c>ui.navigate</c>, so every window follows it. Not
/// meant for direct
/// use: the shell renders it.</summary>
/// <remarks>Flow: the prerender shows the shared open page, or a deep-linked page; the interactive start runs
/// <c>ui.navigate</c> for a deep link that differs from the shared page (a refusal keeps the shared page and adds a
/// notice, except a
/// Settings tab no scope has: Settings then opens without the tab in every window, and this window shows the link's
/// parameters, so
/// the page shows its first tab, Profile, and names the tab); every later change of the shared page moves the address
/// too. The address
/// <c>/licenses</c> is an alias and reads as <c>/about?part=licenses</c>. Subscriptions start after the first
/// interactive render.
/// <para>Invariant: the host exists only after the licenses are accepted (the shell renders it then, see
/// <c>Shell._ShowPage</c>), and
/// the gate never closes again (<see cref="LicenseGate"/> changes its state only away from Closed), so every page it
/// shows is
/// reachable and it keeps no gate state of its own.</para></remarks>
public partial class PageHost : IDisposable
{
    /// <summary>The page id of the address, or null at <c>/</c>.</summary>
    [Parameter]
    public string? Address { get; set; }

    /// <summary>Raised when another page is shown (the top row's default title follows).</summary>
    [Parameter]
    public EventCallback<PageDeclaration?> OnShown { get; set; }

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (the page components).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The router's navigation.</summary>
    [Inject]
    private NavigationManager _Navigation { get; set; } = null!;

    /// <summary>The window's view state (notices, visibility).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The profile appearance (the language of titles).</summary>
    [Inject]
    private Appearance _Appearance { get; set; } = null!;

    /// <summary>The boundary of the shown page.</summary>
    private PageErrorBoundary? _Boundary;

    /// <summary>The shown page, or null.</summary>
    private PageDeclaration? _Declaration;

    /// <summary>The shown page id.</summary>
    private string _ShownId = string.Empty;

    /// <summary>The shown parameters JSON, or null.</summary>
    private string? _ShownJson;

    /// <summary>The component of the shown page, or null.</summary>
    private Type? _Component;

    /// <summary>The DynamicComponent parameters: <c>Parameters</c> for a typed page, else none.</summary>
    private Dictionary<string, object?> _Parameters = [];

    /// <summary>The address and query handled last (a parent render with the same address does nothing).</summary>
    private (string? Address, string Query)? _Handled;

    /// <summary>A deep link waiting for its <c>ui.navigate</c>, or null.</summary>
    private (string Id, string? Json, string Query)? _DeepLink;

    /// <summary>
    /// The id of the base page Settings. Sync: the declaration of the page in <c>BasePages.All</c>
    /// (NetworkInspector.BaseApp.Core),
    /// which names it by this literal.</summary>
    private const string _SettingsPageId = "settings";

    /// <summary>The query the address <c>/licenses</c> stands for: About at its licenses part.</summary>
    /// <remarks>
    /// Sync: <c>PageRegistry.TryResolveAlias</c> and <c>PageRegistry.LicensesPart</c> (NetworkInspector.BaseApp.Core,
    /// internal),
    /// which resolve the same alias for <c>ui.navigate</c>; <see cref="AboutPage.LicensesPart"/>;
    /// <see cref="AboutPageParameters.Part"/>.</remarks>
    private const string _LicensesPartQuery = "?part=licenses";

    /// <summary>A deep link to Settings whose tab <c>ui.navigate</c> refused: the parameters the shared page got
    /// without the tab, and
    /// the link's parameters this window shows instead while the shared page stays that; null otherwise.</summary>
    private (string? Shared, string? Shown)? _KeptLink;

    /// <summary>The page ids that had no component (one Warning each).</summary>
    private readonly HashSet<string> _Missing = new(StringComparer.Ordinal);

    /// <summary>The watch of the shared open page.</summary>
    private IDisposable? _Watch;

    /// <summary>The coalescer of page-list events.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The key of the boundary: a new boundary per page and parameters, so a new page starts without a
    /// fault.</summary>
    private string _ShownKey => _ShownId + "?" + _ShownJson;

    /// <summary>The shown page's title in the window language.</summary>
    private string _ShownTitle => _Declaration is { } page
        ? page.Title.Resolve(_Composition.Texts, _Appearance.Language)
        : _ShownId;

    /// <summary>Who the shown page belongs to, as people read it: a plugin's UI name, else the declared
    /// owner.</summary>
    private string _ShownOwner
    {
        get
        {
            if (_Declaration is not { } page)
            {
                return WebMessages.Source;
            }

            PluginRow? row = _Composition.Plugins.Rows().FirstOrDefault(row => string.Equals(row.Name, page.Owner,
                StringComparison.Ordinal));
            return row is { } plugin
                ? plugin.UiName
                : page.Owner;
        }
    }

    /// <summary>Resolves what to show for the address.</summary>
    protected override void OnParametersSet()
    {
        string query = new Uri(_Navigation.Uri).Query;
        if (_Handled is { } handled && handled.Address == Address && handled.Query == query)
        {
            return;
        }

        _Handled = (Address, query);
        PageRef shared = _Composition.Pages.OpenPage.Value;

        // The address /licenses is the alias of About's licenses part: it shows and navigates like the deep link
        // /about?part=licenses.
        if (!TryResolveAddress(Address, query, out string? address, out query, out string? aliasProblem))
        {
            _RefuseLink(shared, aliasProblem);
            return;
        }

        if (address is null || _Visible(address) is not { } page)
        {
            // "/" or an address that names no visible page (for example /favicon.ico): the shared page; no state
            // changes.
            _Show(shared);
            return;
        }

        if (!PageQuery.TryToJson(page.Id, page.ParametersType, query, out string? json, out string? problem))
        {
            _RefuseLink(shared, problem);
            return;
        }

        bool same = string.Equals(page.Id, shared.Id, StringComparison.Ordinal) && (query.Length <= 1 || json == shared
            .ParametersJson);
        if (same)
        {
            _Show(shared);
            _DeepLink = null;
            return;
        }

        // A deep link: shown at once, and made the shared page by command after the render.
        _DeepLink = (page.Id, json, query);
        _Show(new PageRef(page.Id, json));
    }

    /// <summary>The address and query the host reads: the alias <c>/licenses</c> reads as <c>about</c> with
    /// <c>?part=licenses</c>; every other address stays as it is.</summary>
    /// <param name="address">The page id of the address, or null at <c>/</c>.</param>
    /// <param name="query">The query of the address with its <c>?</c>, or empty.</param>
    /// <param name="resolved">The page id to read: <c>about</c> for the alias, else <paramref name="address"/>.</param>
    /// <param name="resolvedQuery">The query to read: <c>?part=licenses</c> for the alias, else
    /// <paramref name="query"/>.</param>
    /// <param name="problem">For the alias with a query of its own:
    /// <c>Page licenses: query parameter {query} is not valid.</c> (the
    /// sentence of a page without parameters, because the alias takes none).</param>
    /// <returns><see langword="false"/> only for the alias with a query.</returns>
    internal static bool TryResolveAddress(string? address, string query, out string? resolved,
        out string resolvedQuery,
        [NotNullWhen(false)] out string? problem)
    {
        resolved = address;
        resolvedQuery = query;
        problem = null;
        if (!string.Equals(address, BasePages.LicensesId, StringComparison.Ordinal))
        {
            return true;
        }

        // The alias takes no parameters of its own: a query is refused with the sentence of a page without parameters.
        if (!PageQuery.TryToJson(BasePages.LicensesId, null, query, out _, out problem))
        {
            return false;
        }

        resolved = BasePages.AboutId;
        resolvedQuery = _LicensesPartQuery;
        return true;
    }

    /// <summary>Refuses a deep link whose query does not read: shows the shared page, drops the link, and in an
    /// interactive window
    /// adds a notice with the sentence (the prerender has no notices).</summary>
    /// <param name="shared">The shared open page.</param>
    /// <param name="problem">The sentence of <see cref="PageQuery.TryToJson"/>.</param>
    private void _RefuseLink(PageRef shared, string problem)
    {
        _Show(shared);
        _DeepLink = null;
        if (RendererInfo.IsInteractive)
        {
            _Session.AddNotice(new ShellNotice("deep-link", problem, null, null));
        }
    }

    /// <summary>Subscribes after the first interactive render, reconciles a deep link, and moves the address to the
    /// shared page.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Watch is null)
        {
            _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnSourceRefresh), 10, _Session,
                _Composition.Messages);
            _Composition.Pages.PagesChanged += _OnSourceChanged;
            _Watch = _Composition.UiState.Watch(_Composition.Pages.OpenPage, page => _ = InvokeAsync(() =>
                _FollowShared(page)));
            if (_DeepLink is null)
            {
                _FollowShared(_Composition.Pages.OpenPage.Value);
            }
        }

        if (_DeepLink is { } link)
        {
            _DeepLink = null;
            await _NavigateAsync(link.Id, link.Json).ConfigureAwait(true);
        }
    }

    /// <summary>Runs <c>ui.navigate</c> for a deep link; a refusal keeps the shared page and adds a notice with the
    /// sentence, except
    /// the Settings page's refusal of its tab (<see cref="IsRefusedSettingsTab"/>): Settings opens without the tab and
    /// this window
    /// keeps the link's parameters (<see cref="_KeptLink"/>); when that second call is refused too, the notice path
    /// runs.</summary>
    /// <param name="id">The page id.</param>
    /// <param name="json">The parameters, or null.</param>
    /// <returns>A task.</returns>
    private async Task _NavigateAsync(string id, string? json)
    {
        JsonCommandAnswer answer = await _Commands.RunAsync("ui.navigate", _NavigateJson(id, json), toastOnRefusal: false)
            .ConfigureAwait(true);
        if (answer.Ok)
        {
            return;
        }

        // The Settings page names an unknown tab itself: open Settings without the tab in every window and keep showing
        // the link's
        // parameters here, so the page shows its first tab (Profile) and its sentence. An agent's ui.navigate keeps its
        // refusal.
        if (IsRefusedSettingsTab(id, answer.Error))
        {
            string? shared = WithoutTab(json);
            _KeptLink = (shared, json);
            JsonCommandAnswer opened = await _Commands.RunAsync("ui.navigate", _NavigateJson(id, shared), toastOnRefusal: false)
                .ConfigureAwait(true);
            if (opened.Ok)
            {
                return;
            }

            _KeptLink = null;
        }

        _Session.AddNotice(new ShellNotice("deep-link", answer.Error?.Message ?? id, null, null));
        _FollowShared(_Composition.Pages.OpenPage.Value);
    }

    /// <summary>The parameters of <c>ui.navigate</c>: the page and, when given, its parameters.</summary>
    /// <param name="id">The page id.</param>
    /// <param name="json">The parameters JSON object, or null.</param>
    /// <returns>The JSON text.</returns>
    private static string _NavigateJson(string id, string? json)
    {
        JsonObject parameters = new() { ["page"] = id };
        if (json is not null)
        {
            parameters["parameters"] = JsonNode.Parse(json);
        }

        return parameters.ToJsonString();
    }

    /// <summary>Whether a refusal of <c>ui.navigate</c> is the Settings page's refusal of its tab, which the page shows
    /// itself.</summary>
    /// <param name="id">The page id of the deep link.</param>
    /// <param name="error">The refusal, or null.</param>
    /// <returns><see langword="true"/> for <c>InvalidParameters</c> naming <c>tab</c> on the Settings page: a tab no
    /// scope has
    /// (<c>PageRegistry.CheckSettingsParameters</c>) or one the strict read refused.</returns>
    /// <remarks>Sync: the page id <c>settings</c> of <c>BasePages.All</c> and the parameter name <c>tab</c> of
    /// <see cref="SettingsPageParameters"/>.</remarks>
    internal static bool IsRefusedSettingsTab(string id, CommandError? error) =>
        string.Equals(id, _SettingsPageId, StringComparison.Ordinal)
        && error is { Code: CommandErrorCode.InvalidParameters, Parameter: "tab" };

    /// <summary>A parameters JSON object without its member <c>tab</c>.</summary>
    /// <param name="json">The parameters as the deep link read them (a JSON object), or null.</param>
    /// <returns>The object without <c>tab</c>; null when nothing is left or the text is no JSON object.</returns>
    internal static string? WithoutTab(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(json) is not JsonObject parsed)
            {
                return null;
            }

            _ = parsed.Remove("tab");
            return parsed.Count == 0
                ? null
                : parsed.ToJsonString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The shared page changed: show it, note a removed page, and move the address so it names the shown
    /// page.</summary>
    /// <param name="page">The shared open page.</param>
    private void _FollowShared(PageRef page)
    {
        // A page that left the visible list while shown here: one notice in this window.
        if (_Declaration is { } previous && !string.Equals(previous.Id, page.Id, StringComparison.Ordinal) && _Visible(
            previous.Id) is null)
        {
            string title = previous.Title.Resolve(_Composition.Texts, _Appearance.Language);
            _Session.AddNotice(new ShellNotice(Invariant($"page-removed-{previous.Id}"), _Texts.Current.PageRemoved(title), null,
                null));
        }

        _Show(page);
        string target = "/" + page.Id + PageQuery.ToQuery(page.ParametersJson);
        string current = "/" + _Navigation.ToBaseRelativePath(_Navigation.Uri);
        if (!string.Equals(current, target, StringComparison.Ordinal))
        {
            _Handled = (page.Id, new Uri(_Navigation.ToAbsoluteUri(target).AbsoluteUri).Query);
            _Navigation.NavigateTo(target, new NavigationOptions { ReplaceHistoryEntry = current == "/" });
        }

        StateHasChanged();
    }

    /// <summary>Whether two parameter texts say the same: equal JSON, with members whose value is null left out and no
    /// parameters
    /// equal to an empty object.</summary>
    /// <param name="left">The one text, or null.</param>
    /// <param name="right">The other text, or null.</param>
    /// <returns><see langword="true"/> when they mean the same parameters; false for text that is no JSON
    /// object.</returns>
    internal static bool SameParameters(string? left, string? right)
    {
        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return true;
        }

        return _WithoutNulls(left) is { } a && _WithoutNulls(right) is { } b && JsonNode.DeepEquals(a, b);
    }

    /// <summary>A parameter object without its null members.</summary>
    /// <param name="json">The text, or null (an empty object).</param>
    /// <returns>The object, or null when the text is no JSON object.</returns>
    private static JsonObject? _WithoutNulls(string? json)
    {
        if (json is null)
        {
            return [];
        }

        try
        {
            if (JsonNode.Parse(json) is not JsonObject parsed)
            {
                return null;
            }

            foreach (string name in parsed.Where(static member => member.Value is null).Select(static member => member
                .Key).ToArray())
            {
                _ = parsed.Remove(name);
            }

            return parsed;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Takes a page: its declaration, its component, and its parameters.</summary>
    /// <param name="page">The page.</param>
    private void _Show(PageRef page)
    {
        // Settings opened without the link's unknown tab: this window keeps showing the link's parameters, so the page
        // names the
        // tab. Any other shared page ends that.
        if (_KeptLink is { } kept)
        {
            if (string.Equals(page.Id, _SettingsPageId, StringComparison.Ordinal) && SameParameters(page.ParametersJson,
                kept.Shared))
            {
                page = page with { ParametersJson = kept.Shown };
            }
            else
            {
                _KeptLink = null;
            }
        }

        // The shared page after a deep link carries the same parameters in the core's normalized form (for example with
        // null
        // members): keep the shown form, so the page keeps its key and is not built again (a rebuild drops what the
        // person typed).
        if (string.Equals(page.Id, _ShownId, StringComparison.Ordinal) && SameParameters(_ShownJson, page
            .ParametersJson))
        {
            page = page with { ParametersJson = _ShownJson };
        }

        PageDeclaration? declaration = _Visible(page.Id);
        bool changed = !ReferenceEquals(declaration, _Declaration);
        _Declaration = declaration;
        _ShownId = page.Id;
        _ShownJson = page.ParametersJson;
        _Component = null;
        _Parameters = [];
        if (_Web.Pages.TryGet(page.Id, out Type? component))
        {
            _Component = component;
            if (declaration?.ParametersType is { } type)
            {
                _Parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Parameters"] = _Read(type, page
                    .ParametersJson) };
            }
        }
        else if (_Missing.Add(page.Id))
        {
            _Composition.Messages.Emit(MessageType.Warning, WebMessages.Source, Invariant($"Page {page.Id} has no component in this application."));
        }

        if (changed)
        {
            _ = OnShown.InvokeAsync(declaration);
        }
    }

    /// <summary>Reads typed parameters; the stored JSON passed the strict reading of <c>ui.navigate</c> or of the deep
    /// link.</summary>
    /// <param name="type">The parameters type.</param>
    /// <param name="json">The JSON, or null for the defaults.</param>
    /// <returns>The parameters, or null when they do not read (the page shows its defaults).</returns>
    private static object? _Read(Type type, string? json)
    {
        try
        {
            return JsonSerializer.Deserialize(json ?? "{}", type, BaseJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A visible page by id, or null.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The declaration, or null.</returns>
    private PageDeclaration? _Visible(string id)
    {
        foreach (PageDeclaration page in _Composition.Pages.Visible)
        {
            if (string.Equals(page.Id, id, StringComparison.Ordinal))
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>The page list changed: show the shared page again (its declaration, its component). A shown page that
    /// left
    /// the list stays until the start page follows by command, so <see cref="_FollowShared"/> still knows its title for
    /// the notice.</summary>
    private void _OnSourceRefresh()
    {
        PageRef shared = _Composition.Pages.OpenPage.Value;
        if (string.Equals(shared.Id, _ShownId, StringComparison.Ordinal) && _Visible(shared.Id) is not null)
        {
            _Show(shared);
            StateHasChanged();
        }
    }

    /// <summary>Retries the faulted page.</summary>
    /// <returns>A completed task.</returns>
    private Task _RecoverAsync()
    {
        _Boundary?.Recover();
        return Task.CompletedTask;
    }

    /// <summary>A page-list event (any thread).</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Stops the subscriptions.</summary>
    public void Dispose()
    {
        _Composition.Pages.PagesChanged -= _OnSourceChanged;
        _Watch?.Dispose();
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>The boundary around one page: a throwing page shows the fault card and becomes one Error on the Messages
/// page.</summary>
/// <remarks>Not meant for direct use: the page host renders it.</remarks>
public class PageErrorBoundary : ErrorBoundary
{
    /// <summary>The page id, for the source of the Error.</summary>
    [Parameter]
    public string? PageId { get; set; }

    /// <summary>Who the page belongs to (a plugin's UI name), the source of the Error.</summary>
    [Parameter]
    public string? Owner { get; set; }

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Emits one Error from the page's owner naming the page and the failure, with the exception.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns>A completed task.</returns>
    protected override Task OnErrorAsync(Exception exception)
    {
        _Composition.Messages.Emit(MessageType.Error, Owner ?? WebMessages.Source,
            Invariant($"Page {PageId} failed to show: {ContributionBoundary.SafeMessage(exception)}"), exception);
        return Task.CompletedTask;
    }
}
