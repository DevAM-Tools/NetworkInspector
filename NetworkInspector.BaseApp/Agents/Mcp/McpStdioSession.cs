// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Mcp;

/// <summary>Runs one MCP session on standard input and output until the input ends or a stop source fires.</summary>
/// <remarks>
/// Security: a plugin that writes to the console would inject text into the protocol stream (tampering). Mitigation:
/// the raw
/// standard output stream is taken first, then Console.Out is redirected to standard error before the core composes and
/// any plugin
/// loads; only the MCP transport writes to the raw stream. Rejected: filtering stdout lines (a forged JSON-RPC line
/// passes any
/// filter). Residual risk: a plugin that opens the process's stdout handle itself bypasses the redirect.
/// The input is read through LineLimitedStream: a line above agent.requestSize ends the session with one Error message.
/// Token: this session has no HTTP listener and therefore no access token; access.requireToken has no effect here (one
/// Info
/// message says so) because standard output belongs to the protocol and the process is the one the client itself
/// started.
/// Residual risk: none beyond the process boundary; whoever can start the executable and talk to its streams owns the
/// session.
/// </remarks>
internal static class McpStdioSession
{
    /// <summary>Runs the session; returns 0 when the input ended or a stop fired, the core's exit code when it did not
    /// compose.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="seams">The seams; in process both stream seams are set.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="InvalidOperationException">An in-process run without both stream seams (a test
    /// bug).</exception>
    public static async Task<int> RunAsync(ApplicationIdentity identity, CoreBuilder core, WebRegistrations web,
        HostSeams seams,
        CancellationToken cancellationToken)
    {
        // 1. Take the protocol streams, then move every other console write to standard error, before any plugin code
        // can run.
        Stream protocolOut = seams.OwnsProcess
            ? Console.OpenStandardOutput()
            : seams.StdioOut ?? throw new InvalidOperationException("An in-process --mcp-stdio run needs both stream seams.");
        Stream protocolIn = seams.OwnsProcess
            ? Console.OpenStandardInput()
            : seams.StdioIn ?? throw new InvalidOperationException("An in-process --mcp-stdio run needs both stream seams.");
        if (seams.OwnsProcess)
        {
            Console.SetOut(Console.Error);
        }

        // The writer the seams captured as standard output must not reach the protocol stream either.
        HostSeams quiet = seams with { Output = seams.Error };

        // 2. Compose the core (no HTTP host); a problem is one sentence on standard error. The stop outlives a forced
        // end in process:
        //    the session disposes it when its own shutdown is over.
        AppStop stop = AppStop.Create(seams, identity.DisplayName, cancellationToken);
        return await stop.UntilEndAsync(_RunUntilShutdownAsync(identity, core, web, seams, quiet, protocolIn,
            protocolOut, stop))
            .ConfigureAwait(false);
    }

    /// <summary>Composes the core, serves the session, and shuts down; disposes the stop at its end.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="quiet">The seams whose standard output is standard error.</param>
    /// <param name="protocolIn">The protocol input.</param>
    /// <param name="protocolOut">The protocol output.</param>
    /// <param name="stop">The stop of the session; owned from here on.</param>
    /// <returns>0 when the input ended or a stop fired, the core's exit code when it did not compose.</returns>
    private static async Task<int> _RunUntilShutdownAsync(ApplicationIdentity identity, CoreBuilder core,
        WebRegistrations web, HostSeams seams,
        HostSeams quiet, Stream protocolIn, Stream protocolOut, AppStop stop)
    {
        using AppStop owned = stop;
        web.Stop = stop;
        CoreStartResult start = await core.BuildAsync(stop.Token).ConfigureAwait(false);
        if (start.Composition is not { } composition)
        {
            if (start.Problem is not null)
            {
                await seams.Error.WriteLineAsync(start.Problem).ConfigureAwait(false);
            }

            return start.ExitCode;
        }

        // From now on a forced end names the shutdown's step and writes its line to the log file too.
        stop.Attach(composition);
        try
        {
            WebSessionParts parts = WebSessionParts.Open(composition, web, quiet, listens: false);
            await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable partsScope = parts.ConfigureAwait(
                false);
            return await _ServeAsync(identity, composition, parts, protocolIn, protocolOut, stop).ConfigureAwait(false);
        }
        finally
        {
            await composition.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Starts the plugins when the gate is open and serves the protocol until the input ends or the stop
    /// fires.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="parts">The session parts.</param>
    /// <param name="protocolIn">The protocol input.</param>
    /// <param name="protocolOut">The protocol output.</param>
    /// <param name="stop">The stop.</param>
    /// <returns>0.</returns>
    private static async Task<int> _ServeAsync(ApplicationIdentity identity, CoreComposition composition,
        WebSessionParts parts, Stream protocolIn,
        Stream protocolOut, AppStop stop)
    {
        // 3. Plugins: start them now when the gate is open, so the first tools/list after initialize sees their
        // commands.
        parts.PluginStartup.Begin(composition.StartPluginsWhenAcceptedAsync(stop.Token));

        // 4. Serve: the session is one listed client; each tool call counts as one of its requests.
        AgentParts agents = parts.Agents;
        McpServer? server = null;
        using IDisposable session = agents.Clients.AddSession(AgentSurface.Mcp, () => Volatile.Read(ref server)
            ?.ClientInfo?.Name);
        AgentTools tools = new(parts.AgentRunner, parts.PageRows, () => agents.Clients.TouchSession(session));
        McpServerOptions options = new();
        McpSetup.Configure(options, identity, tools);
        Limit requestSize = agents.Limits.RequestSize;
        using LineLimitedStream input = new(protocolIn, requestSize, length => composition.Messages.Emit(MessageType
            .Error, WebMessages.Source,
            BaseAppLimits.HitMessage(requestSize, Invariant(
                $"An MCP input line is longer than {BaseAppLimits.AgentRequestSize.Format(requestSize.Value)}"))));
        ILoggerFactory loggers = parts.Registrations.Loggers;
        StreamServerTransport transport = new(input, protocolOut, identity.Name, loggers);
        await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable transportScope = transport.ConfigureAwait(
            false);
        McpServer created = McpServer.Create(transport, options, loggers, serviceProvider: null);
        Volatile.Write(ref server, created);
        await using (created.ConfigureAwait(false))
        {
            try
            {
                await created.RunAsync(stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.Token.IsCancellationRequested)
            {
                // A stop source fired (app.exit, Ctrl+C, the caller): the session ends normally.
            }
        }

        // 5. Shutdown: the closing work first (the jobs, the settings, and the UI state are still usable), then the
        // plugin start is
        //    observed; the caller disposes the composition.
        await composition.RunClosingWorkAsync(CancellationToken.None).ConfigureAwait(false);
        composition.Shutdown.Set("ending the plugin start");
        await parts.PluginStartup.EndAsync().ConfigureAwait(false);
        return ExitCodes.Done;
    }
}
