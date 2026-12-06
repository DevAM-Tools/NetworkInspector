// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp;

/// <summary>One built application: runs one start (web, no UI) or one command-line form, then returns the exit
/// code.</summary>
/// <remarks><see cref="RunAsync(CancellationToken)"/> runs once; a second call throws. Exit codes: 0 done (also a
/// cancelled start and
/// <c>--help</c>), 1 understood but failed, 2 usage or identity problem, 130 ended at once by a second stop signal
/// during the shutdown.
/// Architecture: docs/architecture.md § BaseApp.
/// Sync: the usage text of <c>CommandLineParser</c> ↔ NetworkInspector.BaseApp/README.md § Start options.</remarks>
public sealed class BaseApp : IAsyncDisposable
{
    #region Configuration and state

    /// <summary>The identity checked first in every run.</summary>
    private readonly ApplicationIdentity _Identity;

    /// <summary>The parsed command line.</summary>
    private readonly CommandLine _CommandLine;

    /// <summary>The application's default port.</summary>
    private readonly int _DefaultPort;

    /// <summary>The frozen core builder; composed by the start forms.</summary>
    private readonly CoreBuilder _Core;

    /// <summary>The web registrations of this run.</summary>
    private readonly WebRegistrations _Web;

    /// <summary>The application's services, copied into the host container.</summary>
    private readonly IServiceCollection _Services;

    /// <summary>0 until <see cref="RunAsync(CancellationToken)"/> starts; interlocked so a second call fails at
    /// once.</summary>
    private int _Ran;

    /// <summary>Stores the parts of one run; called by <see cref="BaseApplicationBuilder.Build"/> only.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="commandLine">The command line.</param>
    /// <param name="defaultPort">The default port.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="services">The application's services.</param>
    internal BaseApp(ApplicationIdentity identity, CommandLine commandLine, int defaultPort, CoreBuilder core,
        WebRegistrations web,
        IServiceCollection services)
    {
        _Identity = identity;
        _CommandLine = commandLine;
        _DefaultPort = defaultPort;
        _Core = core;
        _Web = web;
        _Services = services;
    }

    #endregion

    #region Run

    /// <summary>Runs the form the command line selected and returns the process exit code.</summary>
    /// <param name="cancellationToken">Ends the run like Ctrl+C: a start cancelled before the host listens returns 0
    /// silently.</param>
    /// <returns>0 done, 1 understood but failed, 2 usage or identity problem; a second Ctrl+C or SIGTERM during the
    /// shutdown ends the
    /// process at once with 130 (this task then never completes).</returns>
    /// <exception cref="InvalidOperationException">The method ran before.</exception>
    /// <remarks>With <c>--desktop</c> the call blocks the calling thread until the application ended, because the
    /// windows need that
    /// thread, and returns an already completed task; on macOS it must be the process main thread, so call it from
    /// <c>Main</c> before
    /// any <see langword="await"/>, as <c>return await builder.Build().RunAsync();</c> does.</remarks>
    public Task<int> RunAsync(CancellationToken cancellationToken = default) => RunAsync(HostSeams.ForProcess(),
        cancellationToken);

    /// <summary>Runs with explicit console, browser, time, and port seams; the in-process tests call this
    /// overload.</summary>
    /// <param name="seams">Console writers, browser launcher, time source, port override, start notification.</param>
    /// <param name="cancellationToken">See <see cref="RunAsync(CancellationToken)"/>.</param>
    /// <returns>See <see cref="RunAsync(CancellationToken)"/>.</returns>
    /// <exception cref="InvalidOperationException">The method ran before.</exception>
    internal async Task<int> RunAsync(HostSeams seams, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (Interlocked.Exchange(ref _Ran, 1) != 0)
        {
            throw new InvalidOperationException("RunAsync runs once per BaseApp.");
        }

        // The identity first: a broken identity must not create a settings folder or print anything else.
        if (!_Identity.TryValidate(out string? identityProblem))
        {
            await seams.Error.WriteLineAsync(Invariant($"Application identity: {identityProblem}")).ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        // A usage problem found by CreateBuilder is reported now; errors win over --help.
        if (_CommandLine.Problem is not null)
        {
            await seams.Error.WriteLineAsync(_CommandLine.Problem).ConfigureAwait(false);
            if (_CommandLine.IsVerb)
            {
                await seams.Error.WriteLineAsync(VerbLineParser.UsageLine(CommandLineParser.ExecutableName(_Identity),
                    _CommandLine.Verb))
                    .ConfigureAwait(false);
            }

            return ExitCodes.Usage;
        }

        try
        {
            return _CommandLine.Verb switch
            {
                CommandLineVerb.Help => _WriteHelp(seams),
                CommandLineVerb.McpStdio => await McpStdioSession.RunAsync(_Identity, _Core, _Web, seams,
                    cancellationToken).ConfigureAwait(false),
                CommandLineVerb.Run or CommandLineVerb.CommandHelp or CommandLineVerb.LicenseShow or CommandLineVerb
                    .LicenseAccept =>
                    await VerbRunner.RunAsync(_Identity, _CommandLine, _Core, _Web, seams, cancellationToken)
                        .ConfigureAwait(false),
                _ => await WebSession.RunAsync(_Identity, _CommandLine.Start, _DefaultPort, _Core, _Web, _Services,
                    seams, cancellationToken)
                    .ConfigureAwait(false),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A start the caller cancelled is no failure: exit 0 and print nothing.
            return ExitCodes.Done;
        }
    }

    /// <summary>Writes the usage text to standard output.</summary>
    /// <param name="seams">The console writers.</param>
    /// <returns>0.</returns>
    private int _WriteHelp(HostSeams seams)
    {
        seams.Output.Write(CommandLineParser.Usage(_Identity));
        seams.Output.Flush();
        return ExitCodes.Done;
    }

    /// <summary>Nothing to release: every run disposes what it opened before it returns.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    #endregion
}
