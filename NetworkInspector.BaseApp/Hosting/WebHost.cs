// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>How a host start ended.</summary>
internal enum WebHostOutcome : byte
{
    /// <summary>Listening.</summary>
    Started,

    /// <summary>No port could be bound.</summary>
    Failed,

    /// <summary>The start was cancelled.</summary>
    Cancelled,
}

/// <summary>The result of a host start. Immutable.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="App">The running application, or null.</param>
/// <param name="PreferredPort">The port asked for.</param>
/// <param name="Port">The bound port.</param>
/// <param name="FellBack">Whether the preferred port was taken.</param>
/// <param name="Problem">The sentence of a failure, or null.</param>
internal sealed record WebHostStart(WebHostOutcome Outcome, WebApplication? App, int PreferredPort, int Port,
    bool FellBack, string? Problem)
{
    /// <summary>A failed start.</summary>
    /// <param name="problem">The sentence.</param>
    /// <returns>The result.</returns>
    public static WebHostStart Failed(string problem) => new(WebHostOutcome.Failed, null, 0, 0, false, problem);

    /// <summary>A cancelled start.</summary>
    /// <returns>The result.</returns>
    public static WebHostStart Cancelled() => new(WebHostOutcome.Cancelled, null, 0, 0, false, null);
}

/// <summary>Builds and starts the ASP.NET Core application of one start: loopback-only Kestrel, guard first, Blazor
/// Server, REST.
/// Stateless; thread-safe.</summary>
/// <remarks>A taken preferred port falls back to a system-chosen one. Rejected: probing the port with a temporary
/// socket (a race
/// between probe and bind).</remarks>
internal static class WebHost
{
    /// <summary>Starts the host on the preferred port, falling back to a free one; with <c>--port auto</c> or
    /// <c>app.portAuto</c> on,
    /// on a port the system picks, without a fallback.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="options">The start options.</param>
    /// <param name="defaultPort">The application's default port.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="parts">The session parts.</param>
    /// <param name="services">The application's services.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The result.</returns>
    /// <remarks>Order of the port: the test seam, then <c>--port n</c> (the command line wins for one run, also over
    /// the switch), then
    /// <c>--port auto</c> or <c>app.portAuto</c> (port 0), then <c>app.port</c>.</remarks>
    public static async Task<WebHostStart> StartAsync(ApplicationIdentity identity, StartOptions options,
        int defaultPort, CoreComposition composition,
        WebSessionParts parts, IServiceCollection services, HostSeams seams, CancellationToken cancellationToken)
    {
        int preferred = seams.PortOverride ?? options.Port ?? (options.PortAuto || WebSettings.ReadPortAuto(composition)
            ? 0
            : WebSettings.ReadPort(composition, defaultPort));

        // Port 0 binds once to a port the system picks: nothing to fall back from, so no taken-port message can follow.
        bool fallbackAllowed = preferred != 0;
        try
        {
            WebApplication first = _Build(identity, composition, parts, services, seams, preferred);
            if (await _TryStartAsync(first, fallbackAllowed, preferred, cancellationToken).ConfigureAwait(
                false) is { } firstResult)
            {
                return firstResult;
            }

            // The preferred port is taken: the system chooses one.
            WebApplication second = _Build(identity, composition, parts, services, seams, 0);
            try
            {
                await second.StartAsync(cancellationToken).ConfigureAwait(false);
                return new WebHostStart(WebHostOutcome.Started, second, preferred, _BoundPort(second), true, null);
            }
            catch (Exception exception) when (exception is IOException or SocketException)
            {
                await second.DisposeAsync().ConfigureAwait(false);
                return WebHostStart.Failed(Invariant($"Cannot listen on 127.0.0.1: {_Reason(exception)}"));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return WebHostStart.Cancelled();
        }
    }

    /// <summary>Starts on the preferred port; null when it is taken and a fallback is allowed.</summary>
    /// <param name="app">The application.</param>
    /// <param name="fallbackAllowed">Whether a taken port falls back.</param>
    /// <param name="preferred">The preferred port.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The result, or null to fall back.</returns>
    private static async Task<WebHostStart?> _TryStartAsync(WebApplication app, bool fallbackAllowed, int preferred,
        CancellationToken cancellationToken)
    {
        // A port another process holds (AddressInUseException inside Kestrel's IOException) or one the system refuses
        // (Windows
        // excluded range: SocketError.AccessDenied) falls back to a free port.
        try
        {
            await app.StartAsync(cancellationToken).ConfigureAwait(false);
            return new WebHostStart(WebHostOutcome.Started, app, preferred, _BoundPort(app), false, null);
        }
        catch (IOException exception) when (fallbackAllowed && exception.InnerException is AddressInUseException)
        {
            await app.DisposeAsync().ConfigureAwait(false);
            return null;
        }
        catch (SocketException exception) when (fallbackAllowed && exception.SocketErrorCode == SocketError
            .AccessDenied)
        {
            await app.DisposeAsync().ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            await app.DisposeAsync().ConfigureAwait(false);
            return WebHostStart.Failed(Invariant($"Cannot listen on 127.0.0.1:{preferred}: {_Reason(exception)}"));
        }
    }

    /// <summary>Builds the application of one start.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="parts">The session parts.</param>
    /// <param name="applicationServices">The application's services.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="port">The port to bind; 0 lets the system choose.</param>
    /// <returns>The built, not yet started application.</returns>
    private static WebApplication _Build(ApplicationIdentity identity, CoreComposition composition,
        WebSessionParts parts,
        IServiceCollection applicationServices, HostSeams seams, int port)
    {
        // The application name selects the static web assets manifests ({name}.staticwebassets.*.json) and the scoped
        // CSS bundle;
        // null keeps the entry assembly, which is the application in a real process.
        WebApplicationOptions options = new() { Args = [], ContentRootPath = AppContext.BaseDirectory, ApplicationName =
            seams.ApplicationName };
        WebApplicationBuilder builder = WebApplication.CreateBuilder(options);

        // Security: appsettings.json, ASPNETCORE_URLS, and Kestrel__Endpoints__* could add a non-loopback endpoint
        // (information
        // disclosure, remote control). Mitigation: no configuration source at all; the one endpoint is set in code
        // below. Rejected:
        // WebApplication.CreateEmptyBuilder (routing, static web assets, and logging would be wired by hand). Residual
        // risk: none
        // for endpoints; environment-driven framework switches other than endpoints are ignored too.
        builder.Configuration.Sources.Clear();
        builder.WebHost.UseStaticWebAssets();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            // The one endpoint; its connection middleware removes the agent client row when Kestrel closes the
            // connection.
            // Invariant: HttpContext.Connection.Id equals ConnectionContext.ConnectionId, and
            // IConnectionItemsFeature.Items of a
            // request is the ConnectionContext.Items of its connection, so Touch and Closed see one key and one mark.
            AgentClients clients = parts.Agents.Clients;
            kestrel.Listen(seams.ListenAddress, port, listen => listen.Use(next => async connection =>
            {
                try
                {
                    await next(connection).ConfigureAwait(false);
                }
                finally
                {
                    clients.Closed(connection.ConnectionId, connection.Items);
                }
            }));
        });

        // Diagnostic logging: only the base provider; its level follows log.level live.
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        builder.Logging.AddProvider(new SharedLoggerProvider(parts.LoggerProvider));
        TimeSpan wait = parts.ShutdownWait();
        builder.Services.Configure<HostOptions>(host => host.ShutdownTimeout = wait);

        // Services the components inject: the composition and the web parts, then the application's own.
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddSingleton(identity);
        builder.Services.AddSingleton(composition);
        DesktopHostState desktopState = new();
        builder.Services.AddSingleton(desktopState);
        builder.Services.AddSingleton(provider => new DesktopCloseFlow(composition, parts.Registrations, provider
            .GetRequiredService<ITexts<BaseTexts>>()));
        builder.Services.AddSingleton(parts.Registrations);
        builder.Services.AddSingleton(parts.Registrations.MenuEntries);
        builder.Services.AddSingleton(parts.Registrations.Icons);
        builder.Services.AddSingleton(parts.AgentRunner);
        builder.Services.AddSingleton(new OpenApiDocumentCache(composition));

        // The look: style assets (the scoped bundle is linked only when the application has one) and the profile
        // appearance.
        WebRegistrations registrations = parts.Registrations;
        builder.Services.AddSingleton(provider => new StyleAssets(registrations.Style, registrations.BaseSheet
            ?? BaseStylesheet.Load(),
            _ScopedBundle(provider.GetRequiredService<IWebHostEnvironment>(), identity)));
        builder.Services.AddSingleton(new Appearance(composition));

        // The shell: texts in the window language, and the per-window services (one per circuit).
        builder.Services.AddSingleton(typeof(ITexts<>), typeof(TextsAccessor<>));
        builder.Services.AddScoped<ShellSession>();
        builder.Services.AddScoped<ShellScript>();
        builder.Services.AddScoped<ShellCommands>();
        builder.Services.AddScoped(static provider => new SettingsNotices(provider
            .GetRequiredService<CoreComposition>(),
            provider.GetRequiredService<ShellSession>(), provider.GetRequiredService<ShellCommands>(), provider
                .GetRequiredService<ITexts<BaseTexts>>()));
        builder.Services.AddScoped<PopupLauncher>();
        builder.Services.AddScoped(static provider => new PopoverService(provider.GetRequiredService<ShellSession>()));
        builder.Services.AddScoped(static provider => new ToastService(provider.GetRequiredService<ShellScript>()));
        builder.Services.AddScoped(static provider => new ContextMenuService(provider
            .GetRequiredService<CoreComposition>().Actions));
        builder.Services.AddScoped(_ => new TipSources(composition.Messages));

        // One clipboard writer per circuit: writes go to the window whose person acted.
        builder.Services.AddScoped<ClipboardWriter>();

        // MCP over streamable HTTP, stateless: every call is one bounded POST; no session state to bound, no long-held
        // GET stream.
        // Rejected: stateful sessions (sessions and a GET event stream would hold agent slots without end).
        AgentTools tools = parts.Tools;
        builder.Services.AddMcpServer(mcp => McpSetup.Configure(mcp, identity, tools))
            .WithHttpTransport(static transport => transport.SessionMode = HttpServerSessionMode.Stateless);
        builder.Services.AddScoped<WindowSession>();
        builder.Services.AddScoped<CircuitHandler, WindowCircuitHandler>();
        foreach (ServiceDescriptor descriptor in applicationServices)
        {
            builder.Services.Add(descriptor);
        }

        WebApplication app = builder.Build();

        // Pipeline order is part of the security design: the guard runs before routing and before any body read.
        app.UseMiddleware<LoopbackGuardMiddleware>();
        app.UseMiddleware<DesktopHostMarker>();
        app.UseMiddleware<AccessGateMiddleware>();
        app.UseMiddleware<WindowConnectionMiddleware>();
        app.UseMiddleware<ApiHeadersMiddleware>();
        app.UseMiddleware<AgentLimitsMiddleware>();
        app.UseRouting();
        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapStyleEndpoints(app.Services.GetRequiredService<StyleAssets>());
        app.MapShellEndpoints(composition);
        RestEndpoints.Map(app);
        _ = app.MapMcp("/mcp");
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        return app;
    }

    /// <summary>The scoped CSS bundle of the application (<c>/{application name}.styles.css</c>) when it exists as a
    /// static asset.</summary>
    /// <param name="environment">The host environment; its application name is the entry assembly's in a real process
    /// and the
    /// application's assembly in an in-process test (<see cref="HostSeams.ApplicationName"/>).</param>
    /// <param name="identity">The application; its name stands in when the host has no application name.</param>
    /// <returns>The path, or null.</returns>
    private static string? _ScopedBundle(IWebHostEnvironment environment, ApplicationIdentity identity)
    {
        string name = environment.ApplicationName is { Length: > 0 } application
            ? application
            : identity.Name;
        string bundle = Invariant($"{name}.styles.css");
        return environment.WebRootFileProvider.GetFileInfo(bundle).Exists
            ? "/" + bundle
            : null;
    }

    /// <summary>The longest wait of the stop for the windows that were connected when it began to end, before the
    /// host's services
    /// are disposed. Internal tuning: ending a circuit persists and disposes its components, which takes
    /// milliseconds.</summary>
    private static readonly TimeSpan _WindowsEndWait = TimeSpan.FromSeconds(10);

    /// <summary>How long the server keeps a window whose connection the stop aborted before it ends it: 500 ms.
    /// Internal tuning: long
    /// enough for the answer of a call from the window's script that was still running at the abort (its answer is sent
    /// from a pool
    /// thread after the call; once the window has ended, the framework's answer fails with a
    /// <see cref="NullReferenceException"/> on a
    /// task nothing awaits), short enough not to hold the exit noticeably.</summary>
    private static readonly TimeSpan _StopRetention = TimeSpan.FromMilliseconds(500);

    /// <summary>Makes the server end every window whose connection goes down from now on after 500 ms, instead of
    /// keeping it minutes
    /// for a reconnect; call it right before the window connections are aborted.</summary>
    /// <param name="app">The running application.</param>
    /// <param name="windows">The open windows.</param>
    /// <returns>The task of <see cref="WindowCounter.EndConnectedAsync"/>: it completes when every window connected now
    /// has ended.
    /// Hand it to <see cref="StopAsync"/>.</returns>
    /// <remarks>
    /// Why: a window whose connection drops is kept by the server for
    /// <see cref="CircuitOptions.DisconnectedCircuitRetentionPeriod"/>
    /// (3 minutes by default), and its end runs then on a task that nothing awaits. When the host's services were
    /// disposed before
    /// that, the end fails with an <see cref="ObjectDisposedException"/>, and the failed task surfaces in
    /// <see cref="TaskScheduler.UnobservedTaskException"/>: in a process that hosts several runs, as an Error of every
    /// run still
    /// alive. A retention of 500 ms ends the window during the host's stop, while its services exist; the stop then
    /// waits for it.
    /// Rejected: a retention of zero (a call from the window's script that ended just before the abort answers after
    /// the window
    /// ended, and the framework's answer then fails on a task nothing awaits).
    /// Why the options object: the circuit registry reads the retention from the one <see cref="CircuitOptions"/>
    /// instance of
    /// <see cref="Microsoft.Extensions.Options.IOptions{TOptions}"/> at each disconnect, and no public call ends a kept
    /// circuit.
    /// Also rejected: <see cref="CircuitOptions.DisconnectedCircuitMaxRetained"/> of 0 for the whole run (a short
    /// network loss would end
    /// the window), and ending kept circuits by reflection on framework internals. Residual: a window that disconnected
    /// before the
    /// stop is still kept; its late end can fail the same way and is then reported by
    /// <see cref="UnobservedTaskReporter"/>.
    /// <para>Thread safety: the write happens before <see cref="WindowConnections.CloseAll"/>, whose cancel publishes
    /// it to the
    /// threads that handle the disconnects; a <see cref="TimeSpan"/> write is one aligned 64-bit store.</para>
    /// </remarks>
    public static Task EndWindowsOnDisconnect(WebApplication app, WindowCounter windows)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(windows);
        app.Services.GetRequiredService<IOptions<CircuitOptions>>().Value.DisconnectedCircuitRetentionPeriod =
            _StopRetention;
        return windows.EndConnectedAsync();
    }

    /// <summary>Stops the host gracefully, bounded by <paramref name="wait"/>, waits up to 10 s for
    /// <paramref name="windowsEnded"/>,
    /// and disposes the host.</summary>
    /// <param name="app">The application.</param>
    /// <param name="wait">The bound; infinite for none.</param>
    /// <param name="windowsEnded">The task of <see cref="EndWindowsOnDisconnect"/>.</param>
    /// <returns>A task.</returns>
    /// <remarks>Invariant: the host's services are disposed only after the windows connected at the stop have ended (or
    /// the 10 s
    /// passed), so no window's end runs against disposed services. A wait that runs out is not an error of the stop:
    /// the late end
    /// fails on its own, and <see cref="UnobservedTaskReporter"/> reports it.</remarks>
    public static async Task StopAsync(WebApplication app, TimeSpan wait, Task windowsEnded)
    {
        ArgumentNullException.ThrowIfNull(windowsEnded);
        using CancellationTokenSource timeout = wait == Timeout.InfiniteTimeSpan
            ? new CancellationTokenSource()
            : new CancellationTokenSource(wait);
        try
        {
            await app.StopAsync(timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            // The windows end while the host stops (their connections were aborted); wait for them before their
            // services go.
            await windowsEnded.WaitAsync(_WindowsEndWait).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await app.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The one bound port.</summary>
    /// <param name="app">The started application.</param>
    /// <returns>The port.</returns>
    /// <exception cref="InvalidOperationException">Not exactly one address (a broken invariant).</exception>
    private static int _BoundPort(WebApplication app)
    {
        IServerAddressesFeature? feature = app.Services
            .GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features
            .Get<IServerAddressesFeature>();
        if (feature is null)
        {
            throw new InvalidOperationException("The host has no server address feature.");
        }

        ICollection<string> addresses = feature.Addresses;
        if (addresses.Count != 1 || !Uri.TryCreate(addresses.First(), UriKind.Absolute, out Uri? uri))
        {
            throw new InvalidOperationException(Invariant($"The host listens on {addresses.Count} addresses; exactly one was expected."));
        }

        return uri.Port;
    }

    /// <summary>The operating system's reason: the innermost message.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The reason.</returns>
    private static string _Reason(Exception exception)
    {
        Exception inner = exception;
        while (inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }

        return inner.Message;
    }

    /// <summary>Lends the run's provider to one host without letting the host dispose it (a fallback builds a second
    /// host).</summary>
    /// <param name="inner">The run's provider.</param>
    private sealed class SharedLoggerProvider(BaseLoggerProvider inner) : ILoggerProvider
    {
        /// <inheritdoc/>
        public ILogger CreateLogger(string categoryName) => inner.CreateLogger(categoryName);

        /// <summary>Nothing: the run owns the provider.</summary>
        public void Dispose()
        {
            // The provider lives as long as the run, not as long as one host.
        }
    }
}
