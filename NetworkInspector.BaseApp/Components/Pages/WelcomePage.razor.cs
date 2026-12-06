// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The Welcome page: the display name, the welcome content of the application and of each plugin in cards, and
/// the agent
/// card with the loopback address, the REST, OpenAPI, and MCP addresses, the command-line form, whether a token is
/// required, and
/// the connected agent clients.</summary>
/// <remarks>
/// <para>Security: the agent card never shows the token or the start key; it names where the token is printed instead.
/// The client
/// names are untrusted text (cleaned by <see cref="AgentClients"/>: control and format characters replaced, at most 100
/// characters) and render as text only.</para>
/// <para>The client list follows <see cref="AgentClients.Changed"/> (a connect or a close) through one
/// <see cref="RefreshCoalescer"/>
/// and is re-read once a second while the page shows, because the last request moves without an event. It reads the
/// in-process
/// list, not the command <c>agents.list</c>, so showing the page writes nothing to the command log. Not thread-safe:
/// used on its
/// circuit's dispatcher; the event handler and the timer only signal the coalescer, which is thread-safe.</para>
/// </remarks>
public partial class WelcomePage : IDisposable
{
    #region Configuration and state

    /// <summary>The most client rows the card shows; a line names how many more exist.</summary>
    /// <remarks>A display rule, not a limit: the full list is <c>agents.list</c>, bounded by
    /// <c>agent.clientsListed</c>; twenty rows
    /// keep the card readable beside the addresses.</remarks>
    private const int _MaxShownClients = 20;

    /// <summary>The application's identity.</summary>
    [Inject]
    private ApplicationIdentity _Identity { get; set; } = null!;

    /// <summary>The web registrations (contributions, address, token state, agent clients).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The composition (the messages of a failing refresh).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state (the coalescer's visibility rule).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The zone the times show in.</summary>
    [Inject]
    private DisplayZone _Zone { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>Ends the once-a-second re-read.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The welcome contents.</summary>
    private ImmutableArray<ItemContribution> _Items = [];

    /// <summary>Whether the plugin commits and the clients are watched.</summary>
    private bool _Subscribed;

    /// <summary>Bounds the client re-reads after the first interactive render; null before it.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The client list this page follows, or null (no agent session yet, or stdio only).</summary>
    private AgentClients? _Followed;

    /// <summary>The listed clients, oldest first, as last read.</summary>
    private IReadOnlyList<AgentClientItem> _Clients = [];

    /// <summary>The open agent connections over <c>agent.clientsListed</c>, as last read.</summary>
    private int _Unlisted;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The loopback root, for example <c>http://127.0.0.1:5100/</c>.</summary>
    private string _Root => _Web.Root is { } root
        ? root.AbsoluteUri
        : string.Empty;

    /// <summary>Whether agents need the access token now.</summary>
    private bool _TokenRequired => _Web.Token is { IsOn: true };

    /// <summary>The executable name of the command-line form.</summary>
    private string _Exe => Environment.ProcessPath is { } path
        ? Path.GetFileNameWithoutExtension(path)
        : _Identity.Name;

    /// <summary>The client rows the card shows: the first <see cref="_MaxShownClients"/>.</summary>
    private IReadOnlyList<AgentClientItem> _Shown => _Clients.Count <= _MaxShownClients
        ? _Clients
        : [.. _Clients.Take(_MaxShownClients)];

    #endregion

    #region Contents and clients

    /// <summary>Reads the contents and the clients.</summary>
    protected override void OnInitialized()
    {
        _Items = _Web.Shell.Welcome;
        _ReadClients();
    }

    /// <summary>Follows plugin commits and the clients after the first interactive render; a change between the
    /// prerender and the
    /// subscription is not lost (the first signal reads again).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Subscribed)
        {
            return;
        }

        _Subscribed = true;
        _Web.Shell.Changed += _OnContributionsChanged;
        _OnContributionsChanged(this, EventArgs.Empty);
        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnClientsRefresh), 10, _Session,
            _Composition.Messages);
        _Followed = _Web.Agents?.Clients;
        if (_Followed is not null)
        {
            _Followed.Changed += _OnClientsChanged;
        }

        _Refresh.Signal();
        _ = _TickAsync(_Stop.Token);
    }

    /// <summary>A plugin committed (loader thread): re-read on the dispatcher.</summary>
    /// <param name="sender">The contributions.</param>
    /// <param name="args">The event.</param>
    private void _OnContributionsChanged(object? sender, EventArgs args) => _ = InvokeAsync(() =>
    {
        if (_Web.Shell.Welcome != _Items)
        {
            _Items = _Web.Shell.Welcome;
            StateHasChanged();
        }
    });

    /// <summary>A client connected or closed on any thread: one signal to the coalescer.</summary>
    /// <param name="sender">The clients.</param>
    /// <param name="args">The event.</param>
    private void _OnClientsChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>A coalesced refresh on the dispatcher: reads the clients and renders.</summary>
    private void _OnClientsRefresh()
    {
        _ReadClients();
        StateHasChanged();
    }

    /// <summary>Reads the listed clients and the unlisted count; none before the agent session started.</summary>
    private void _ReadClients()
    {
        if (_Web.Agents is { } agents)
        {
            _Clients = agents.Clients.Read();
            _Unlisted = agents.Clients.Unlisted;
        }
    }

    /// <summary>Signals a re-read every second while the page shows: the last request of a client moves without an
    /// event.</summary>
    /// <param name="cancellationToken">Ends the loop when the page leaves.</param>
    /// <returns>A task that never faults.</returns>
    private async Task _TickAsync(CancellationToken cancellationToken)
    {
        try
        {
            using PeriodicTimer timer = new(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                _Refresh?.Signal();
            }
        }
        catch (OperationCanceledException)
        {
            // The page left.
        }
    }

    /// <summary>The surface word of a client in the window language (<c>REST</c>, <c>MCP</c>,
    /// <c>Command line</c>).</summary>
    /// <param name="client">The client.</param>
    /// <returns>The word.</returns>
    private string _Surface(AgentClientItem client) => _T.Word(client.Surface.ToString().ToLowerInvariant());

    /// <summary>A time in the display zone.</summary>
    /// <param name="time">The instant.</param>
    /// <returns>The text.</returns>
    private string _Time(DateTimeOffset time) => DisplayFormat.Time(time, _Zone.Zone);

    #endregion

    #region Disposal

    /// <summary>Stops following the commits and the clients, the coalescer, and the timer.</summary>
    public void Dispose()
    {
        _Web.Shell.Changed -= _OnContributionsChanged;
        if (_Followed is not null)
        {
            _Followed.Changed -= _OnClientsChanged;
        }

        _Stop.Cancel();
        _Refresh?.Dispose();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
