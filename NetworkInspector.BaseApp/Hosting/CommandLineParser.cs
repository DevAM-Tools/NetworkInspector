// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>
/// Parses the process arguments into a <see cref="CommandLine"/>: one pass, the first problem wins and stops the pass;
/// <c>--help</c>
/// applies only when no problem was found. Stateless; thread-safe.
/// </summary>
/// <remarks>Sync: <see cref="Usage"/> ↔ NetworkInspector.BaseApp/README.md § Start options.</remarks>
internal static class CommandLineParser
{
    #region Options

    /// <summary>The options that take a value.</summary>
    private const string _Port = "--port";

    /// <summary>The settings folder option.</summary>
    private const string _SettingsPath = "--settings-path";

    /// <summary>The profile option.</summary>
    private const string _Profile = "--profile";

    /// <summary>The run override option.</summary>
    private const string _Set = "--set";

    /// <summary>The license hash option.</summary>
    private const string _AcceptLicenses = "--accept-licenses";

    /// <summary>The desktop flag.</summary>
    private const string _Desktop = "--desktop";

    /// <summary>The no-UI flag.</summary>
    private const string _NoUi = "--no-ui";

    /// <summary>The no-browser flag.</summary>
    private const string _NoBrowser = "--no-browser";

    /// <summary>The help flag.</summary>
    private const string _Help = "--help";

    /// <summary>Serve MCP on standard input and output.</summary>
    private const string _McpStdio = "--mcp-stdio";

    /// <summary>The smallest port.</summary>
    private const int _MinPort = 1024;

    /// <summary>The largest port.</summary>
    private const int _MaxPort = 65535;

    /// <summary>The value of <c>--port</c> that asks the system for a free port at this start.</summary>
    /// <remarks>A word of its own, compared ordinally like every option: <c>0</c> (the socket form of "any port") stays
    /// refused, so
    /// a mistyped number never turns into a system port, and <c>AUTO</c> is refused as option names in another case
    /// are.</remarks>
    private const string _PortAuto = "auto";

    /// <summary>The sentence of a <c>--port</c> without a value.</summary>
    private const string _PortMissing = "--port needs a value between 1024 and 65535 or auto.";

    #endregion

    #region Parse

    /// <summary>Parses the arguments.</summary>
    /// <param name="args">The process arguments.</param>
    /// <returns>The command line; <see cref="CommandLine.Problem"/> holds the first usage problem.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // A verb word anywhere (after the options and their values) selects the verb grammar.
        int verbIndex = VerbLineParser.FindVerb(args);
        if (verbIndex >= 0)
        {
            return VerbLineParser.Parse(args, verbIndex);
        }

        State state = new();
        string? problem = null;
        for (int index = 0; index < args.Count && problem is null; index++)
        {
            string argument = args[index] ?? string.Empty;
            problem = _ParseOne(args, ref index, argument, state);
        }

        if (problem is null && state.Desktop && state.NoUi)
        {
            problem = "--desktop and --no-ui cannot be combined.";
        }

        // The stdio form has no window and no HTTP listener: the options of those make no sense with it.
        if (problem is null && state.McpStdio && _FirstWindowOption(state) is { } windowOption)
        {
            problem = Invariant($"--mcp-stdio cannot be combined with {windowOption}.");
        }

        StartMode mode = state.Desktop
            ? StartMode.Desktop
            : state.NoUi || state.McpStdio ? StartMode.NoUi : StartMode.Web;
        StartOptions start = new(mode, state.NoBrowser, state.Port, state.SettingsPath, state.Profile, state.Overrides,
            state.Hash, state.PortAuto);
        CommandLineVerb verb = problem is not null
            ? CommandLineVerb.Start
            : state.Help ? CommandLineVerb.Help : state.McpStdio ? CommandLineVerb.McpStdio : CommandLineVerb.Start;
        return new CommandLine(verb, start, problem);
    }

    /// <summary>Parses one argument (and its value).</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="index">The index; advanced past a consumed value.</param>
    /// <param name="argument">The argument.</param>
    /// <param name="state">The options so far.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _ParseOne(IReadOnlyList<string> args, ref int index, string argument, State state)
    {
        if (!argument.StartsWith("--", StringComparison.Ordinal))
        {
            return Invariant($"Unexpected argument {argument}; see --help.");
        }

        switch (argument)
        {
            case _Desktop or _NoUi or _NoBrowser or _Help or _McpStdio:
                return _Flag(argument, state);
            case _Port:
            {
                string? missing = _TakeValue(args, ref index, out string? port, _PortMissing);
                if (missing is not null)
                {
                    return missing;
                }

                return _SetPort(port!, state);
            }

            case _SettingsPath or _Profile or _AcceptLicenses or _Set:
            {
                string? missing = _TakeValue(args, ref index, out string? value, Invariant($"{argument} needs a value."));
                if (missing is not null)
                {
                    return missing;
                }

                return _SetValue(argument, value!, state);
            }

            default:
                return Invariant($"Unknown option {argument}; see --help.");
        }
    }

    /// <summary>The first option given that needs a window or an HTTP listener, in usage order.</summary>
    /// <param name="state">The options.</param>
    /// <returns>The option, or null.</returns>
    private static string? _FirstWindowOption(State state)
    {
        if (state.Desktop)
        {
            return _Desktop;
        }

        if (state.NoUi)
        {
            return _NoUi;
        }

        if (state.NoBrowser)
        {
            return _NoBrowser;
        }

        return state.Port is null && !state.PortAuto
            ? null
            : _Port;
    }

    /// <summary>Sets a flag once.</summary>
    /// <param name="argument">The flag.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Flag(string argument, State state)
    {
        if (!state.Seen.Add(argument))
        {
            return Invariant($"{argument} is given more than once.");
        }

        switch (argument)
        {
            case _Desktop:
                state.Desktop = true;
                break;
            case _NoUi:
                state.NoUi = true;
                break;
            case _NoBrowser:
                state.NoBrowser = true;
                break;
            case _McpStdio:
                state.McpStdio = true;
                break;
            default:
                state.Help = true;
                break;
        }

        return null;
    }

    /// <summary>Takes the value after an option; a missing value or another option in its place is the
    /// problem.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="index">The index of the option; advanced to the value.</param>
    /// <param name="value">The value.</param>
    /// <param name="missing">The sentence of a missing value.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _TakeValue(IReadOnlyList<string> args, ref int index, out string? value, string missing)
    {
        value = null;
        if (index + 1 >= args.Count || (args[index + 1] ?? string.Empty).StartsWith("--", StringComparison.Ordinal))
        {
            return missing;
        }

        index++;
        value = args[index];
        return null;
    }

    /// <summary>Sets the port once: a number in 1024–65535, or <c>auto</c> for a port the system picks at this
    /// start.</summary>
    /// <param name="text">The value.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _SetPort(string text, State state)
    {
        if (!state.Seen.Add(_Port))
        {
            return Invariant($"{_Port} is given more than once.");
        }

        // The word first: it is no number, so the number path below never sees it and never accepts 0 in its place.
        if (string.Equals(text, _PortAuto, StringComparison.Ordinal))
        {
            state.PortAuto = true;
            return null;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int port)
            || port is < _MinPort or > _MaxPort)
        {
            return Invariant($"--port {WebMessages.Clip(text)} is not a port between 1024 and 65535 or auto.");
        }

        state.Port = port;
        return null;
    }

    /// <summary>Sets a valued option: once for every option but <c>--set</c>, whose keys must be unique.</summary>
    /// <param name="argument">The option.</param>
    /// <param name="value">The value.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _SetValue(string argument, string value, State state)
    {
        if (argument == _Set)
        {
            return _AddOverride(value, state);
        }

        if (!state.Seen.Add(argument))
        {
            return Invariant($"{argument} is given more than once.");
        }

        switch (argument)
        {
            case _SettingsPath:
                state.SettingsPath = value;
                return null;
            case _Profile:
                state.Profile = value;
                return null;
            default:
                if (value.Length != 64 || !value.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
                {
                    return "--accept-licenses needs the 64-character hash that 'license show' prints.";
                }

                state.Hash = value;
                return null;
        }
    }

    /// <summary>Adds one <c>--set key=value</c>.</summary>
    /// <param name="value">The text after <c>--set</c>.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _AddOverride(string value, State state)
    {
        int equals = value.IndexOf('=', StringComparison.Ordinal);
        string key = equals > 0
            ? value[..equals].Trim()
            : string.Empty;
        if (key.Length == 0)
        {
            return Invariant($"--set {WebMessages.Clip(value)} needs the form key=value.");
        }

        if (!state.Keys.Add(key))
        {
            return Invariant($"--set {WebMessages.Clip(key)} is given twice.");
        }

        state.Overrides.Add(new RunOverride(key, value[(equals + 1)..]));
        return null;
    }

    /// <summary>The options collected by one pass. Not thread-safe; one per parse.</summary>
    private sealed class State
    {
        /// <summary>Options seen once already.</summary>
        internal HashSet<string> Seen { get; } = new(StringComparer.Ordinal);

        /// <summary>Override keys seen.</summary>
        internal HashSet<string> Keys { get; } = new(StringComparer.Ordinal);

        /// <summary>The overrides in order.</summary>
        internal List<RunOverride> Overrides { get; } = [];

        /// <summary><c>--desktop</c>.</summary>
        internal bool Desktop { get; set; }

        /// <summary><c>--no-ui</c>.</summary>
        internal bool NoUi { get; set; }

        /// <summary><c>--no-browser</c>.</summary>
        internal bool NoBrowser { get; set; }

        /// <summary><c>--mcp-stdio</c>.</summary>
        internal bool McpStdio { get; set; }

        /// <summary><c>--help</c>.</summary>
        internal bool Help { get; set; }

        /// <summary><c>--port</c> as a number.</summary>
        internal int? Port { get; set; }

        /// <summary><c>--port auto</c>.</summary>
        internal bool PortAuto { get; set; }

        /// <summary><c>--settings-path</c>.</summary>
        internal string? SettingsPath { get; set; }

        /// <summary><c>--profile</c>.</summary>
        internal string? Profile { get; set; }

        /// <summary><c>--accept-licenses</c>.</summary>
        internal string? Hash { get; set; }
    }

    #endregion

    #region Usage

    /// <summary>The usage text.</summary>
    /// <param name="identity">The application's identity.</param>
    /// <returns>The text, ending with a line break.</returns>
    /// <remarks>Sync: NetworkInspector.BaseApp/README.md § Start options.</remarks>
    public static string Usage(ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        string exe = Environment.ProcessPath is { } path
            ? Path.GetFileNameWithoutExtension(path)
            : identity.Name;
        StringBuilder text = new();
        _ = text.Append(Invariant($"Usage: {exe} [options]\n\nStarts {identity.DisplayName}. Without options it opens the default browser.\n\nOptions:\n"));
        _ = text.Append("  --desktop               Show the application in its own window (needs the desktop package).\n");
        _ = text.Append("  --no-ui                 Start without a window; agents use REST and MCP. Prints the address.\n");
        _ = text.Append("  --no-browser            Do not open the browser; only print the address.\n");
        _ = text.Append("  --port <n>              Preferred port on 127.0.0.1 (1024-65535); a taken port falls back to a free one.\n");
        _ = text.Append("                          --port auto: the system picks a free port at this start; app.port is ignored.\n");
        _ = text.Append("  --settings-path <dir>   Use this settings folder instead of the default one.\n");
        _ = text.Append("  --profile <name>        Use this existing profile for this run only.\n");
        _ = text.Append("  --set <key>=<value>     Set a setting for this run only; repeat for more. Never stored.\n");
        _ = text.Append("  --accept-licenses <h>   Accept the license set with hash h (from 'license show') before the start.\n");
        _ = text.Append("  --mcp-stdio             Serve MCP on standard input and output; no window, no HTTP.\n");
        _ = text.Append("  --help                  Show this help and exit.\n");

        // The verb forms: each attaches to the running instance of the settings folder when exactly one runs.
        _ = text.Append("\nCommands (attach to the running instance of the settings folder, else run standalone):\n");
        _ = text.Append(Invariant($"  {exe} run <command> --param <name>=<value> --json\n"));
        _ = text.Append("      Run one command. Also: --params-file <file>, --target <kind:instance>, --yes, --dry-run,\n");
        _ = text.Append("      --attach | --standalone, --token-stdin (read the access token from standard input).\n");
        _ = text.Append(Invariant($"  {exe} help <command>\n"));
        _ = text.Append("      Describe one command: parameters and examples. Without a name: every command.\n");
        _ = text.Append(Invariant($"  {exe} license show --json\n"));
        _ = text.Append("      Show the license inventory and its hash.\n");
        _ = text.Append(Invariant($"  {exe} license accept <hash>\n"));
        _ = text.Append("      Accept the license inventory with this hash.\n");
        _ = text.Append("  Common: --settings-path <dir>, --profile <name>, --set <key>=<value> (standalone only).\n");
        _ = text.Append("  Exit codes: 0 done, 1 the command failed, 2 usage problem.\n");
        return text.ToString();
    }

    /// <summary>The executable name of the usage texts.</summary>
    /// <param name="identity">The application's identity.</param>
    /// <returns>The file name without extension, or the identity name.</returns>
    public static string ExecutableName(ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return Environment.ProcessPath is { } path
            ? Path.GetFileNameWithoutExtension(path)
            : identity.Name;
    }

    #endregion
}
