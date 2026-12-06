// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Holds the plugin start task, so an agent that accepted the licenses waits until the plugins
/// settled.</summary>
/// <remarks>Thread safety: the task is published once with <c>Volatile.Write</c>.</remarks>
internal sealed class PluginStartup
{
    /// <summary>The start task, or null before <see cref="Begin"/>.</summary>
    private Task? _Start;

    /// <summary>Stores the start.</summary>
    /// <param name="start">The start of the plugins.</param>
    public void Begin(ValueTask start) => Volatile.Write(ref _Start, start.AsTask());

    /// <summary>Waits until the plugins settled.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task.</returns>
    public Task WaitSettledAsync(CancellationToken cancellationToken) => Volatile.Read(ref _Start) is { } start
        ? start.WaitAsync(cancellationToken)
        : Task.CompletedTask;

    /// <summary>Observes the start at shutdown; a cancelled start is normal.</summary>
    /// <returns>A task.</returns>
    public async Task EndAsync()
    {
        if (Volatile.Read(ref _Start) is not { } start)
        {
            return;
        }

        try
        {
            await start.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The run ended before the licenses were accepted or while the plugins started.
        }
    }
}

/// <summary>
/// The parts of one web session that live as long as the run: the access token, sessions, start links, logging, the
/// exception
/// reporters, the live web settings, the plugin start, and the agent runner. Opened after the composition, disposed
/// before it.
/// </summary>
/// <remarks>Thread safety: built on the run's thread; the parts are thread-safe themselves; the settings handler runs
/// outside locks.</remarks>
internal sealed class WebSessionParts : IAsyncDisposable
{
    #region State

    /// <summary>The composition.</summary>
    private readonly CoreComposition _Composition;

    /// <summary>The unobserved task reporter.</summary>
    private readonly UnobservedTaskReporter _Unobserved;

    /// <summary>The unhandled exception reporter.</summary>
    private readonly UnhandledExceptionReporter _Unhandled;

    /// <summary>The handler of applied settings.</summary>
    private readonly EventHandler<SettingsAppliedEventArgs> _OnApplied;

    /// <summary>The handler of token replacements, or null without a listener.</summary>
    private readonly Action<bool>? _OnReplaced;

    /// <summary>Opens the parts.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="listens">Whether the run has an HTTP listener (false for <c>--mcp-stdio</c>).</param>
    private WebSessionParts(CoreComposition composition, WebRegistrations web, HostSeams seams, bool listens)
    {
        _Composition = composition;
        Registrations = web;
        web.Composition = composition;
        LoggerProvider = web.LoggerProvider;
        LoggerProvider.Attach(composition.Log);
        LoggerProvider.SetLevel(WebSettings.ReadLogLevel(composition));
        _Unobserved = new UnobservedTaskReporter(composition.Messages);
        _Unhandled = new UnhandledExceptionReporter(seams.Error, composition.Log, seams.Time, context => _PluginNameOf(
            composition, context));
        AgentRunner = new AgentCommandRunner(composition, PluginStartup);

        // Agent parts of both transports: the client list, the request slots, the HTTP limits, and the MCP tool set.
        PageRows = composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits.AgentPageRows
            .Key)!; // Non-null: core limit.
        AgentLimits limits = AgentLimits.Of(composition);
        Limit listed = composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
            .AgentClientsListed.Key)!; // Non-null: core limit.
        Agents = new AgentParts(new AgentClients(seams.Time, composition.Messages, listed), new AgentSlots(limits
            .Connections, limits.ConnectionWait,
            seams.Time), limits, seams.Time);
        web.Agents = Agents;
        Tools = new AgentTools(AgentRunner, PageRows);

        // The token exists only with a listener; with the check on, its line is the first line of standard output.
        if (listens)
        {
            AccessToken token = new(seams.Output, web.Redactor, composition.Messages);
            AccessSessions sessions = new();
            StartLinks links = new(seams.Time, composition.Settings.View(SettingScopeId.Application).GetLiveLimit(
                BaseAppLimits.AccessStartLinkLifetime.Key)!,
                web.Redactor);
            _OnReplaced = OnTokenReplaced(sessions, links);
            token.Replaced += _OnReplaced;
            web.Token = token;
            web.Sessions = sessions;
            web.StartLinks = links;
            if (WebSettings.ReadRequireToken(composition))
            {
                token.SwitchOn();
            }
        }
        else if (WebSettings.ReadRequireToken(composition))
        {
            composition.Messages.Emit(MessageType.Info, WebMessages.Source,
                "access.requireToken has no effect with --mcp-stdio: there is no HTTP listener and no token.");
        }

        _OnApplied = (_, args) => _Apply(args);
        composition.Settings.Applied += _OnApplied;
    }

    /// <summary>Opens the parts of one run.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="listens">Whether the run has an HTTP listener.</param>
    /// <returns>The parts.</returns>
    public static WebSessionParts Open(CoreComposition composition, WebRegistrations web, HostSeams seams,
        bool listens) =>
        new(composition, web, seams, listens);

    /// <summary>What a token change does to the sessions and start links: a rotation ends every session except the one
    /// the
    /// rotating window reserved (<see cref="AccessSessions.ReserveKeep"/>); a switch-off ends all; both drop every
    /// start link.</summary>
    /// <param name="sessions">The sessions.</param>
    /// <param name="links">The start links.</param>
    /// <returns>The handler of <see cref="AccessToken.Replaced"/>.</returns>
    /// <remarks>Security: an old token must not keep a browser in. Threat: a session opened with a leaked token
    /// survives the
    /// rotation that was meant to cut it off. Mitigation: every other session ends. Residual risk: an open Blazor
    /// circuit needs no
    /// further HTTP request, so a window already connected keeps working until it reloads.</remarks>
    internal static Action<bool> OnTokenReplaced(AccessSessions sessions, StartLinks links) => rotated =>
    {
        if (rotated)
        {
            sessions.EndAllExcept(sessions.TakeKeep());
        }
        else
        {
            sessions.EndAll();
        }

        links.Clear();
    };

    /// <summary>The registrations.</summary>
    public WebRegistrations Registrations { get; }

    /// <summary>The logging provider.</summary>
    public BaseLoggerProvider LoggerProvider { get; }

    /// <summary>The plugin start.</summary>
    public PluginStartup PluginStartup { get; } = new();

    /// <summary>The agent runner.</summary>
    public AgentCommandRunner AgentRunner { get; }

    /// <summary>The agent parts: client list, request slots, HTTP limits.</summary>
    public AgentParts Agents { get; }

    /// <summary>The live holder of agent.pageRows.</summary>
    public Limit PageRows { get; }

    /// <summary>The MCP tool set of the HTTP transport.</summary>
    public AgentTools Tools { get; }

    #endregion

    #region Run

    /// <summary>The address the run prints: the root without the check, else a start link with a one-time key (never
    /// the token).</summary>
    /// <param name="port">The bound port.</param>
    /// <returns>The address.</returns>
    public Uri EntryAddress(int port) => Registrations.Token is { IsOn: true } && Registrations.StartLinks is { } links
        ? new Uri(Invariant($"http://127.0.0.1:{port}/start?key={links.Issue()}"))
        : new Uri(Invariant($"http://127.0.0.1:{port}/"));

    /// <summary>The graceful stop wait: <c>agent.requestTime</c>, infinite when off.</summary>
    /// <returns>The wait.</returns>
    public TimeSpan ShutdownWait()
    {
        Limit wait = _Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits.AgentRequestTime
            .Key)!;
        return wait.Value.IsOff
            ? Timeout.InfiniteTimeSpan
            : TimeSpan.FromMilliseconds(wait.Ceiling);
    }

    /// <summary>Follows the live web settings.</summary>
    /// <param name="args">The applied keys.</param>
    private void _Apply(SettingsAppliedEventArgs args)
    {
        foreach (string key in args.ChangedSettings)
        {
            switch (key)
            {
                case WebSettings.RequireToken when Registrations.Token is { } token:
                    if (WebSettings.ReadRequireToken(_Composition))
                    {
                        token.SwitchOn();
                    }
                    else
                    {
                        token.SwitchOff();
                    }

                    break;
                case WebSettings.LogLevel:
                    LoggerProvider.SetLevel(WebSettings.ReadLogLevel(_Composition));
                    break;
                case "log.fileEnabled" when _Composition.Log is { } log:
                    log.Enabled = _Composition.Settings.View(SettingScopeId.Application).GetBoolSetting("log.fileEnabled") != false;
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>The plugin text of a load context, read from the plugin report at the moment of a fault.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="context">The load context.</param>
    /// <returns><c>UI name (name)</c>, or null.</returns>
    private static string? _PluginNameOf(CoreComposition composition, AssemblyLoadContext context)
    {
        if (composition.Plugins.Report is not { } report)
        {
            return null;
        }

        foreach (PluginRecord record in report.Plugins)
        {
            if (record.Instance is { } instance && AssemblyLoadContext.GetLoadContext(instance.GetType().Assembly)
                == context)
            {
                return Invariant($"{record.Identity.UiName} ({record.Identity.Name})");
            }
        }

        return null;
    }

    /// <summary>Unregisters the handlers and stops the diagnostic logging; the sessions end.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        _Composition.Settings.Applied -= _OnApplied;
        if (_OnReplaced is not null && Registrations.Token is { } token)
        {
            token.Replaced -= _OnReplaced;
        }

        Registrations.Sessions?.EndAll();
        _Unobserved.Dispose();
        _Unhandled.Dispose();
        LoggerProvider.Attach(null);
        return ValueTask.CompletedTask;
    }

    #endregion
}
