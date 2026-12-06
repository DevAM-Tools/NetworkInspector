// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The form of one run.</summary>
internal enum CommandLineVerb : byte
{
    /// <summary>Start the application (web, desktop, or no UI).</summary>
    Start,

    /// <summary>Print the usage text (<c>--help</c>).</summary>
    Help,

    /// <summary>Serve MCP on standard input and output (<c>--mcp-stdio</c>): no window, no HTTP listener.</summary>
    McpStdio,

    /// <summary>Run one command (<c>run &lt;command&gt;</c>).</summary>
    Run,

    /// <summary>The usage and the catalog, or one command (<c>help [&lt;command&gt;]</c>).</summary>
    CommandHelp,

    /// <summary>The license inventory and its hash (<c>license show</c>).</summary>
    LicenseShow,

    /// <summary>Accept the license inventory of a hash (<c>license accept &lt;hash&gt;</c>).</summary>
    LicenseAccept,
}

/// <summary>The start options of one run; nothing here is stored.</summary>
/// <param name="Mode">Web (default), Desktop (<c>--desktop</c>), or NoUi (<c>--no-ui</c>).</param>
/// <param name="NoBrowser"><c>--no-browser</c>: print the address, open nothing.</param>
/// <param name="Port"><c>--port</c>, 1024–65535, or <see langword="null"/> (also for <c>--port auto</c>).</param>
/// <param name="SettingsPath"><c>--settings-path</c> as given, or <see langword="null"/> for the default
/// folder.</param>
/// <param name="Profile"><c>--profile</c>, or <see langword="null"/> for the stored active profile.</param>
/// <param name="RunOverrides">Every <c>--set key=value</c> in order; keys unique.</param>
/// <param name="AcceptLicensesHash"><c>--accept-licenses</c>: 64 lowercase hex characters, or
/// <see langword="null"/>.</param>
/// <param name="PortAuto"><c>--port auto</c>: the system picks a free port at this start; <c>app.port</c> and
/// <c>app.portAuto</c> are
/// not read. Never together with <paramref name="Port"/> (<c>--port</c> is taken once).</param>
internal sealed record StartOptions(StartMode Mode, bool NoBrowser, int? Port, string? SettingsPath, string? Profile,
    IReadOnlyList<RunOverride> RunOverrides, string? AcceptLicensesHash, bool PortAuto = false);

/// <summary>How a verb reaches the application.</summary>
internal enum AttachMode : byte
{
    /// <summary>Attach when exactly one instance of the settings folder runs, else standalone.</summary>
    Auto,

    /// <summary><c>--attach</c>: only attached; exit 1 when not exactly one instance runs.</summary>
    Attach,

    /// <summary><c>--standalone</c>: a core of its own, never attached.</summary>
    Standalone,
}

/// <summary>The options of a command-line verb.</summary>
/// <param name="Command">The command name of run and help; <see langword="null"/> for help without a name and for
/// license.</param>
/// <param name="Parameters">Each --param in order as (name, value text); names unique.</param>
/// <param name="ParamsFile">--params-file as given, or <see langword="null"/>.</param>
/// <param name="Target">--target as given (checked by TargetInstanceId.TryParse at parse time), or
/// <see langword="null"/>.</param>
/// <param name="Json">--json: one compact JSON object on standard output.</param>
/// <param name="Yes">--yes: confirm a destructive command.</param>
/// <param name="DryRun">--dry-run: report what would happen and change nothing.</param>
/// <param name="Mode">Attach when one instance runs (default), or forced by --attach / --standalone.</param>
/// <param name="Hash">The hash of license accept.</param>
/// <param name="TokenStdin">--token-stdin: read the access token from standard input before an attached call.</param>
internal sealed record VerbOptions(string? Command, IReadOnlyList<KeyValuePair<string, string>> Parameters,
    string? ParamsFile,
    string? Target, bool Json, bool Yes, bool DryRun, AttachMode Mode, string? Hash, bool TokenStdin);

/// <summary>A parsed command line: the form, its options, and the first usage problem (then nothing else is
/// valid).</summary>
/// <param name="Verb">The form; a verb form also when its options have a problem, so the usage line of that verb is
/// shown.</param>
/// <param name="Start">The start options (the common options of a verb live here too).</param>
/// <param name="Problem">The first usage problem, or null.</param>
/// <param name="Call">The options of a verb form; null for the start, help, and stdio forms.</param>
internal sealed record CommandLine(CommandLineVerb Verb, StartOptions Start, string? Problem, VerbOptions? Call = null)
{
    /// <summary>Whether the form is one of the four command-line verbs.</summary>
    public bool IsVerb => Verb is CommandLineVerb.Run or CommandLineVerb.CommandHelp or CommandLineVerb
        .LicenseShow or CommandLineVerb.LicenseAccept;


    /// <summary>The core options of this run; a command line with a problem yields defaults that are never
    /// composed.</summary>
    /// <param name="identity">The application's identity.</param>
    /// <returns>Options for <see cref="CoreBuilder"/>.</returns>
    public CoreOptions ToCoreOptions(ApplicationIdentity identity) =>
        new(identity, IsVerb
            ? StartMode.Tool
            : Start.Mode, Start.SettingsPath, Start.Profile, Start.RunOverrides, IsVerb
            ? null
            : Start.AcceptLicensesHash);
}

/// <summary>Process exit codes of every run form. Immutable constants.</summary>
internal static class ExitCodes
{
    /// <summary>Done, also <c>--help</c> and a cancelled start.</summary>
    public const int Done = 0;

    /// <summary>Understood but failed (settings folder unusable, bind failure, outdated hash, any command error
    /// code).</summary>
    public const int Failed = 1;

    /// <summary>Usage or identity problem.</summary>
    public const int Usage = 2;

    /// <summary>Ended at once by a second stop signal during the shutdown (128 + SIGINT, the code shells give a process
    /// that Ctrl+C
    /// ended).</summary>
    public const int Interrupted = 130;
}
