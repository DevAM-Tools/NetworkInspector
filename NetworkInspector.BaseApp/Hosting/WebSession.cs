// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The one home of the start sequence and the shutdown order of the web forms. Stateless;
/// thread-safe.</summary>
/// <remarks>Shutdown order: the closing work runs first (<see cref="CoreComposition.RunClosingWorkAsync"/>, each piece
/// bounded by
/// <c>app.closingWait</c>), then the host stops (graceful, bounded by <c>agent.requestTime</c>; in-flight requests such
/// as the
/// <c>app.exit</c> answer complete, no new input arrives), then the plugin start task is observed, then the core shuts
/// down in its
/// own order (stop accepting commands, save UI state, stop jobs, stop plugins, flush the log, release settings). Core
/// may not
/// reference the host, so stopping the host first gives the same effect: no new input during the core stages.
/// <para>Architecture: docs/architecture.md § BaseApp.</para></remarks>
internal static class WebSession
{
    /// <summary>Runs one web start (web or no UI) until a stop source fires.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="options">The start options.</param>
    /// <param name="defaultPort">The application's default port.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="services">The application's services.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunAsync(ApplicationIdentity identity, StartOptions options, int defaultPort,
        CoreBuilder core, WebRegistrations web,
        IServiceCollection services, HostSeams seams, CancellationToken cancellationToken)
    {
        // 1. Desktop mode: the window loop needs this thread (the caller's; on macOS it must be the process main
        // thread), so the rest
        // of this run (steps 2–7) moves to the pool and this thread blocks inside the shell until the run ends. Nothing
        // above this
        //    line awaited, so this is still the caller's thread.
        if (options.Mode == StartMode.Desktop)
        {
            if (!services.Any(static descriptor => descriptor.ServiceType == typeof(IDesktopShell)))
            {
                seams.Error.WriteLine("--desktop needs the package NetworkInspector.BaseApp.Desktop: call builder.UseDesktop().");
                return ExitCodes.Usage;
            }

            using DesktopRun desktop = new(seams);
            return desktop.RunOnCallingThread(desktopSeams =>
                _RunWebAsync(identity, options, defaultPort, core, web, services, desktopSeams, cancellationToken));
        }

        return await _RunWebAsync(identity, options, defaultPort, core, web, services, seams, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Steps 2–7 of a run: stop sources, core, host, address, surface, wait, shutdown.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="options">The start options.</param>
    /// <param name="defaultPort">The application's default port.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="services">The application's services.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The exit code; <see cref="ExitCodes.Interrupted"/> at once when a second stop signal ended a run in
    /// process (a real
    /// process ends itself then).</returns>
    private static Task<int> _RunWebAsync(ApplicationIdentity identity, StartOptions options, int defaultPort,
        CoreBuilder core,
        WebRegistrations web, IServiceCollection services, HostSeams seams, CancellationToken cancellationToken)
    {
        // 2. Stop sources: Ctrl+C, SIGTERM (real process only), app.exit, the window, and the caller's token, linked
        // into one. The
        //    stop outlives a forced end in process: the run below disposes it when its own shutdown is over.
        AppStop stop = AppStop.Create(seams, identity.DisplayName, cancellationToken);
        return stop.UntilEndAsync(_RunUntilShutdownAsync(identity, options, defaultPort, core, web, services, seams,
            stop));
    }

    /// <summary>Steps 2–7 after the stop exists: core, host, address, surface, wait, shutdown; disposes the stop at its
    /// end.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="options">The start options.</param>
    /// <param name="defaultPort">The application's default port.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="services">The application's services.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop of the run; owned from here on.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _RunUntilShutdownAsync(ApplicationIdentity identity, StartOptions options,
        int defaultPort, CoreBuilder core,
        WebRegistrations web, IServiceCollection services, HostSeams seams, AppStop stop)
    {
        using AppStop owned = stop;
        web.Stop = stop;
        web.Mode = options.Mode;

        // 3. Compose the core: settings folder, profile, run overrides, messages, log file, registrations, plugin
        // scan, gate.
        CoreStartResult start = await core.BuildAsync(stop.Token).ConfigureAwait(false);
        if (start.Composition is not { } composition)
        {
            if (start.Problem is not null)
            {
                seams.Error.WriteLine(start.Problem);
            }

            return start.ExitCode;
        }

        // From now on a forced end names the shutdown's step and writes its line to the log file too.
        stop.Attach(composition);
        try
        {
            WebSessionParts parts = WebSessionParts.Open(composition, web, seams, listens: true);
            await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable partsScope = parts.ConfigureAwait(
                false);
            return await _ServeAsync(identity, options, defaultPort, composition, parts, services, seams, stop)
                .ConfigureAwait(false);
        }
        finally
        {
            await composition.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Starts the host, prints the address, and serves until the stop.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="options">The start options.</param>
    /// <param name="defaultPort">The default port.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="parts">The session parts.</param>
    /// <param name="services">The application's services.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _ServeAsync(ApplicationIdentity identity, StartOptions options, int defaultPort,
        CoreComposition composition,
        WebSessionParts parts, IServiceCollection services, HostSeams seams, AppStop stop)
    {
        // 4. Host: preferred port, fallback to a free one; a bind failure is one sentence and exit 1.
        WebHostStart host = await WebHost.StartAsync(identity, options, defaultPort, composition, parts, services,
            seams, stop.Token).ConfigureAwait(false);
        if (host.App is not { } app)
        {
            if (host.Problem is not null)
            {
                seams.Error.WriteLine(host.Problem);
            }

            return host.Outcome == WebHostOutcome.Cancelled
                ? ExitCodes.Done
                : ExitCodes.Failed;
        }

        // 5. Attach record first so a caller waiting on the printed address line finds the record on disk at once; it
        //    holds no secret.
        Uri root = new(Invariant($"http://127.0.0.1:{host.Port}/"));
        parts.Registrations.Root = root;
        string? record = null;
        if (AttachRecords.TryWrite(identity, root, composition.SettingsFolder, out string? recordPath,
            out string? recordProblem, seams.AttachFolder))
        {
            record = recordPath;
        }
        else
        {
            composition.Messages.Emit(MessageType.Warning, WebMessages.Source,
                Invariant($"Command-line calls cannot attach to this instance: the attach record was not written: {recordProblem}"));
        }

        // Address line (a start link with a one-time key when the token is on; the token line came first), fallback
        // notice, browser.
        Uri address = parts.EntryAddress(host.Port);
        seams.Output.WriteLine(address.AbsoluteUri);
        seams.Output.Flush();
        if (host.FellBack)
        {
            composition.Messages.Emit(MessageType.Info, WebMessages.Source,
                Invariant($"Port {host.PreferredPort} is taken; {identity.DisplayName} uses {host.Port}"));
        }

        if (options.Mode == StartMode.Web && !options.NoBrowser && !seams.Browser.TryOpen(address,
            out string? browserProblem))
        {
            seams.Error.WriteLine(Invariant($"Could not open the browser: {browserProblem}. Open {address.AbsoluteUri} yourself."));
        }

        // 6. Plugins load when the gate is open (now or on the accept event); the task is kept for agents that accept.
        parts.PluginStartup.Begin(composition.StartPluginsWhenAcceptedAsync(stop.Token));
        int port = host.Port;
        seams.Started?.Invoke(new RunningApp(root, composition, app.Services, stop, () => parts.EntryAddress(port)));

        // 7. Run until a stop source fires, then shut down in order: closing work, host, plugin start, core (in the
        // caller's finally).
        // The closing work runs first, while the windows, the jobs, the settings, and the UI state are still there;
        // each step is
        //    named before it starts, so a second stop signal says what it interrupted.
        await stop.WaitAsync().ConfigureAwait(false);
        await composition.RunClosingWorkAsync(CancellationToken.None).ConfigureAwait(false);
        composition.Shutdown.Set("stopping the web host");
        Task windowsEnded = WebHost.EndWindowsOnDisconnect(app, parts.Registrations.Windows);
        parts.Registrations.Connections.CloseAll();
        await WebHost.StopAsync(app, parts.ShutdownWait(), windowsEnded).ConfigureAwait(false);
        parts.Registrations.Connections.Dispose();
        composition.Shutdown.Set("ending the plugin start");
        await parts.PluginStartup.EndAsync().ConfigureAwait(false);
        if (record is not null)
        {
            AttachRecords.Delete(record);
        }

        return ExitCodes.Done;
    }
}
