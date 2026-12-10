// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI;

/// <summary>
/// Entry point for the Network Inspector CLI tool.
/// Routes to sub-commands: convert, export, interfaces, plugins, settings, profile, licenses.
/// </summary>
/// <remarks>
/// Exit codes:
/// <list type="table">
///   <listheader><term>Code</term><description>Meaning</description></listheader>
///   <item>
///     <term>0</term>
///     <description>Success, also after an orderly stop by the first Ctrl+C or SIGTERM signal.</description>
///   </item>
///   <item><term>1</term><description>Bad arguments, missing options, or validation failure.</description></item>
///   <item>
///     <term>2</term>
///     <description>Failed to open one or more source files or live capture interfaces.</description>
///   </item>
///   <item><term>3</term><description>
/// Runtime failure during processing (I/O, broken standard-output pipe, serialisation, etc.), also an unhandled
/// exception.
///   </description></item>
///   <item>
///     <term>130</term>
///     <description>Interrupted at once by a second Ctrl+C or SIGTERM signal during shutdown.</description>
///   </item>
/// </list>
/// Output channels: results the user asked for go to <see cref="CliIo.Out"/>; usage text (also for <c>--help</c>),
/// errors, warnings,
/// progress, and plugin log lines go to <see cref="CliIo.Error"/>, so a redirected standard output carries nothing but
/// results.
/// Lives in <c>NetworkInspector.CLI.Core</c> so ExitPointGaps can gate coverage; the <c>ni</c>
/// executable forwards to <see cref="RunAsync(string[], Assembly?)"/>.
/// </remarks>
internal static class CliEntry
{
    #region Public API

    /// <summary>Application entry point used by the <c>ni</c> host; the writers are the console.</summary>
    /// <param name="args">The command line arguments.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> RunAsync(string[] args) =>
        RunAsync(args, CliIo.FromConsole(), CancellationToken.None, inventoryAssembly: null);

    /// <summary>Application entry point with an explicit license-inventory assembly; the writers are the
    /// console.</summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="inventoryAssembly">Assembly carrying the embedded license inventory.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> RunAsync(string[] args, Assembly? inventoryAssembly) =>
        RunAsync(args, CliIo.FromConsole(), CancellationToken.None, inventoryAssembly);

    /// <summary>Entry point used by tests: the writers are injected, so parallel tests do not share the
    /// console.</summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="inventoryAssembly">Optional assembly carrying the embedded license inventory.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> RunAsync(string[] args, CliIo io, CancellationToken cancellationToken,
        Assembly? inventoryAssembly = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);

        // Process setup. UTF-8 once per process start: a legacy Windows console code page would mangle names (paths,
        // plugin and
        // setting names) in the output. The setting is process-global and does not touch injected writers (tests).
        Console.OutputEncoding = Encoding.UTF8;

        // Use invariant culture for all parsing/formatting on the CLI thread so that command-line numbers and
        // timestamps are
        // interpreted identically regardless of the host machine's regional settings. The culture flows with the
        // execution
        // context through awaited continuations; sites that format values for output still pass the invariant culture
        // explicitly.
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;

        // No arguments is a usage error (exit 1); only an explicit help request succeeds.
        if (args.Length == 0)
        {
            _PrintUsage(io.Error);
            return (int)ExitCode.ArgumentError;
        }

        try
        {
            // Command names are matched case-insensitively (upper-casing with the invariant culture, so no locale
            // changes the
            // outcome); every command also matches its options this way. "profile" is the only synchronous command: it
            // loads no
            // plugins and only touches profile folders.
            return args[0].ToUpperInvariant() switch
            {
                "CONVERT" => await ConvertCommand.RunAsync(args[1..], io, cancellationToken).ConfigureAwait(false),
                "EXPORT" => await ExportCommand.RunAsync(args[1..], io, cancellationToken).ConfigureAwait(false),
                "INTERFACES" => await InterfacesCommand.RunAsync(args[1..], io, cancellationToken).ConfigureAwait(false),
                "PLUGINS" => await PluginsCommand.RunAsync(args[1..], io, cancellationToken).ConfigureAwait(false),
                "SETTINGS" => await SettingsCommand.RunAsync(args[1..], io, cancellationToken).ConfigureAwait(false),
                "PROFILE" => ProfileCommand.Run(args[1..], io),
                "LICENSES" => LicensesCommand.Run(args[1..], io, inventoryAssembly),
                "--HELP" or "-H" => _PrintUsageAndReturn(io.Error, (int)ExitCode.Success),
                _ => _PrintUnknownCommand(io.Error, args[0]),
            };
        }
        catch (OperationCanceledException)
        {
            // A cancellation that a command's own catch did not translate (for example while the plugins were loading
            // or
            // started). A cancelled run is not a failure: exit code 0, as for Ctrl+C during a conversion or export.
            io.Error.WriteLine("Operation cancelled.");
            return (int)ExitCode.Success;
        }
        catch (Exception ex)
        {
            // Top-level safety net: surface the unhandled error rather than crashing
            // with an opaque .NET stack trace. Per README §Exit Codes, 3 indicates
            // a runtime failure that aborted the run. Only type and message are printed, one line per exception of the
            // InnerException chain; the stack trace is left out on purpose, like in every other error line of the CLI.
            io.Error.WriteLine(Invariant($"Fatal ({ex.GetType().Name}): {ex.Message}"));
            Exception? inner = ex.InnerException;
            while (inner is not null)
            {
                io.Error.WriteLine(Invariant($"  Caused by ({inner.GetType().Name}): {inner.Message}"));
                inner = inner.InnerException;
            }

            return (int)ExitCode.RuntimeError;
        }
    }

    #endregion

    #region Private Helpers

    /// <summary>Prints usage information to the error writer (stdout stays reserved for results, even for
    /// <c>--help</c>).</summary>
    /// <param name="error">The diagnostics writer.</param>
    private static void _PrintUsage(TextWriter error)
    {
        error.WriteLine("Network Inspector CLI");
        error.WriteLine();
        error.WriteLine("Usage: ni <command> [options]");
        error.WriteLine();
        error.WriteLine("Commands:");
        error.WriteLine("  convert     Convert capture files or live traffic between formats (frame-level)");
        error.WriteLine("  export      Parse and export packets to analysis formats");
        error.WriteLine("  interfaces  List local network capture interfaces");
        error.WriteLine("  plugins     List the plugins of this run");
        error.WriteLine("  settings    List, read, change, and reset application and profile settings");
        error.WriteLine("  profile     List, create, rename, and delete settings profiles");
        error.WriteLine("  licenses    Print embedded open-source licenses and third-party notices");
        error.WriteLine();
        error.WriteLine("Use 'ni <command> --help' for more information about a command.");
    }

    /// <summary>Prints usage and returns the given exit code.</summary>
    /// <param name="error">The diagnostics writer.</param>
    /// <param name="exitCode">The exit code to return.</param>
    /// <returns><paramref name="exitCode"/>.</returns>
    private static int _PrintUsageAndReturn(TextWriter error, int exitCode)
    {
        _PrintUsage(error);
        return exitCode;
    }

    /// <summary>Prints an error message for an unknown command, followed by the usage.</summary>
    /// <param name="error">The diagnostics writer.</param>
    /// <param name="command">The command as typed.</param>
    /// <returns><see cref="ExitCode.ArgumentError"/>.</returns>
    private static int _PrintUnknownCommand(TextWriter error, string command)
    {
        error.WriteLine(Invariant($"Unknown command: '{command}'"));
        error.WriteLine();
        _PrintUsage(error);
        return (int)ExitCode.ArgumentError;
    }

    #endregion
}
