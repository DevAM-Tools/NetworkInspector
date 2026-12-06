// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Parses the verb forms of the command line: <c>run</c>, <c>help</c>, <c>license show</c>,
/// <c>license accept</c>.</summary>
/// <remarks>
/// The first argument that is not an option and not the value of an option is the verb word, so options may come before
/// it
/// (<c>--settings-path X run settings.read</c>). Each verb takes its own options and the common ones
/// (<c>--settings-path</c>,
/// <c>--profile</c>, <c>--set</c>, <c>--token-stdin</c>); any other option is refused naming the verb. The first
/// problem wins.
/// Security: there is no <c>--token</c> option and no environment variable for the token: an attached call reads it
/// from
/// standard input with <c>--token-stdin</c>, so no argument list, shell history, or environment holds it.
/// Stateless; thread-safe. Sync: <see cref="CommandLineParser.Usage"/> (the Commands block) and README § Command line.
/// </remarks>
internal static class VerbLineParser
{
    /// <summary>The options that take a value, of every form: their values are never verb words.</summary>
    private static readonly FrozenSet<string> _ValueOptions = FrozenSet.Create(StringComparer.Ordinal, "--port", "--settings-path", "--profile",
        "--set", "--accept-licenses", "--param", "--params-file", "--target");

    /// <summary>The common options of every verb.</summary>
    private static readonly FrozenSet<string> _Common = FrozenSet.Create(StringComparer.Ordinal, "--settings-path", "--profile", "--set",
        "--token-stdin");

    /// <summary>The options of run beyond the common ones.</summary>
    private static readonly FrozenSet<string> _RunOptions = FrozenSet.Create(StringComparer.Ordinal, "--param", "--params-file", "--target",
        "--json", "--yes", "--dry-run", "--attach", "--standalone");

    /// <summary>The options of license show beyond the common ones.</summary>
    private static readonly FrozenSet<string> _LicenseShowOptions = FrozenSet.Create(StringComparer.Ordinal, "--json");

    /// <summary>Finds the verb word: the first argument that is neither an option nor the value of one.</summary>
    /// <param name="args">The arguments.</param>
    /// <returns>Its index, or -1 for the start form.</returns>
    public static int FindVerb(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        for (int index = 0; index < args.Count; index++)
        {
            string argument = args[index] ?? string.Empty;
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                return index;
            }

            // A value option takes the next argument unless that is an option itself (then the value is missing, a
            // usage problem).
            if (_ValueOptions.Contains(argument) && index + 1 < args.Count && !(args[index + 1] ?? string.Empty)
                .StartsWith("--", StringComparison.Ordinal))
            {
                index++;
            }
        }

        return -1;
    }

    /// <summary>Parses a verb form.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="verbIndex">The index of the verb word.</param>
    /// <returns>The command line; its verb is the verb form even with a problem.</returns>
    public static CommandLine Parse(IReadOnlyList<string> args, int verbIndex)
    {
        ArgumentNullException.ThrowIfNull(args);
        string word = args[verbIndex];
        State state = new();
        string? problem = word switch
        {
            "run" or "help" or "license" => null,
            _ => Invariant($"Unknown command word {WebMessages.Clip(word)}; see --help."),
        };

        // 1. Arguments in order: options with their values, and the words after the verb word.
        List<string> words = [];
        for (int index = 0; index < args.Count && problem is null; index++)
        {
            if (index == verbIndex)
            {
                continue;
            }

            string argument = args[index] ?? string.Empty;
            problem = argument.StartsWith("--", StringComparison.Ordinal)
                ? _Option(args, ref index, argument, word, state)
                : _Word(argument, words);
        }

        // 2. The words of the verb and the combinations of options.
        CommandLineVerb verb = _VerbOf(word, words);
        problem ??= _Words(word, words, state) ?? _Combinations(state);

        StartOptions start = new(StartMode.Tool, NoBrowser: false, Port: null, state.SettingsPath, state.Profile, state
            .Overrides, null);
        AttachMode mode = state.Attach
            ? AttachMode.Attach
            : state.Standalone ? AttachMode.Standalone : AttachMode.Auto;
        VerbOptions call = new(state.Command, state.Parameters, state.ParamsFile, state.Target, state.Json, state.Yes,
            state.DryRun, mode, state.Hash,
            state.TokenStdin);
        return new CommandLine(verb, start, problem, call);
    }

    /// <summary>The usage line of a verb, shown under a usage problem of that verb.</summary>
    /// <param name="exe">The executable name.</param>
    /// <param name="verb">The verb form.</param>
    /// <returns>The line.</returns>
    public static string UsageLine(string exe, CommandLineVerb verb) => verb switch
    {
        CommandLineVerb.Run => Invariant(
            $"{exe} run <command> [--param <name>=<value>]... [--params-file <file>] [--target <kind:instance>] [--json] [--yes] [--dry-run] [--attach | --standalone]"),
        CommandLineVerb.CommandHelp => Invariant($"{exe} help [<command>]"),
        _ => Invariant($"{exe} license show [--json] | {exe} license accept <hash>"),
    };

    #region Steps

    /// <summary>The verb form of a word and its following words.</summary>
    /// <param name="word">The verb word.</param>
    /// <param name="words">The words after it.</param>
    /// <returns>The form.</returns>
    private static CommandLineVerb _VerbOf(string word, List<string> words) => word switch
    {
        "run" => CommandLineVerb.Run,
        "help" => CommandLineVerb.CommandHelp,
        _ => words.Count > 0 && words[0] == "accept"
            ? CommandLineVerb.LicenseAccept
            : CommandLineVerb.LicenseShow,
    };

    /// <summary>Collects one word after the verb word.</summary>
    /// <param name="argument">The word.</param>
    /// <param name="words">The words so far.</param>
    /// <returns>Null: words are checked after the pass.</returns>
    private static string? _Word(string argument, List<string> words)
    {
        words.Add(argument);
        return null;
    }

    /// <summary>Checks the words of the verb and keeps the command name or the hash.</summary>
    /// <param name="word">The verb word.</param>
    /// <param name="words">The words after it.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Words(string word, List<string> words, State state)
    {
        switch (word)
        {
            case "run":
                if (words.Count == 0)
                {
                    return "run needs a command name.";
                }

                state.Command = words[0];
                return words.Count > 1
                    ? Invariant($"Unexpected argument {WebMessages.Clip(words[1])}; see --help.")
                    : null;
            case "help":
                state.Command = words.Count > 0 ? words[0] : null;
                return words.Count > 1
                    ? Invariant($"Unexpected argument {WebMessages.Clip(words[1])}; see --help.")
                    : null;
            default:
                return _LicenseWords(words, state);
        }
    }

    /// <summary>Checks <c>license show</c> and <c>license accept &lt;hash&gt;</c>.</summary>
    /// <param name="words">The words after license.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _LicenseWords(List<string> words, State state)
    {
        if (words is ["show"])
        {
            return null;
        }

        if (words.Count == 0 || words[0] != "accept" || words.Count > 2)
        {
            return words.Count > 0 && words[0] == "accept"
                ? "license accept needs the 64-character hash that 'license show' prints."
                : "license needs show or accept <hash>.";
        }

        if (words.Count < 2 || !_IsHash(words[1]))
        {
            return "license accept needs the 64-character hash that 'license show' prints.";
        }

        state.Hash = words[1];
        return null;
    }

    /// <summary>Parses one option of a verb (and its value).</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="index">The index; advanced past a consumed value.</param>
    /// <param name="argument">The option.</param>
    /// <param name="word">The verb word, for the refusal sentence.</param>
    /// <param name="state">The options so far.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Option(IReadOnlyList<string> args, ref int index, string argument, string word, State state)
    {
        // Options of another form or unknown ones are refused naming the verb; their value is skipped with them.
        bool allowed = _Common.Contains(argument)
            || (word == "run" && _RunOptions.Contains(argument))
            || (word == "license" && _LicenseShowOptions.Contains(argument));
        if (!allowed)
        {
            return Invariant($"Unknown option {WebMessages.Clip(argument)} for {WebMessages.Clip(word)}.");
        }

        if (!_ValueOptions.Contains(argument))
        {
            return _Flag(argument, state);
        }

        if (index + 1 >= args.Count || (args[index + 1] ?? string.Empty).StartsWith("--", StringComparison.Ordinal))
        {
            return Invariant($"{argument} needs a value.");
        }

        index++;
        return _Value(argument, args[index] ?? string.Empty, state);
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
            case "--json":
                state.Json = true;
                break;
            case "--yes":
                state.Yes = true;
                break;
            case "--dry-run":
                state.DryRun = true;
                break;
            case "--attach":
                state.Attach = true;
                break;
            case "--standalone":
                state.Standalone = true;
                break;
            default:
                state.TokenStdin = true;
                break;
        }

        return null;
    }

    /// <summary>Sets a value option.</summary>
    /// <param name="argument">The option.</param>
    /// <param name="value">The value.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Value(string argument, string value, State state)
    {
        if (argument is "--param")
        {
            return _Param(value, state);
        }

        if (argument is "--set")
        {
            return _Override(value, state);
        }

        if (!state.Seen.Add(argument))
        {
            return Invariant($"{argument} is given more than once.");
        }

        switch (argument)
        {
            case "--settings-path":
                state.SettingsPath = value;
                return null;
            case "--profile":
                state.Profile = value;
                return null;
            case "--params-file":
                state.ParamsFile = value;
                return null;
            default:
                if (!TargetInstanceId.TryParse(value, out _, out string? problem))
                {
                    return Invariant($"--target {WebMessages.Clip(value)}: {problem}");
                }

                state.Target = value;
                return null;
        }
    }

    /// <summary>Adds one <c>--param name=value</c>.</summary>
    /// <param name="value">The text.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Param(string value, State state)
    {
        int equals = value.IndexOf('=', StringComparison.Ordinal);
        if (equals <= 0)
        {
            return Invariant($"--param {WebMessages.Clip(value)} needs the form name=value.");
        }

        string name = value[..equals];
        if (!state.ParameterNames.Add(name))
        {
            return Invariant($"--param {WebMessages.Clip(name)} is given twice.");
        }

        state.Parameters.Add(new KeyValuePair<string, string>(name, value[(equals + 1)..]));
        return null;
    }

    /// <summary>Adds one <c>--set key=value</c>.</summary>
    /// <param name="value">The text.</param>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Override(string value, State state)
    {
        int equals = value.IndexOf('=', StringComparison.Ordinal);
        string key = equals > 0
            ? value[..equals].Trim()
            : string.Empty;
        if (key.Length == 0)
        {
            return Invariant($"--set {WebMessages.Clip(value)} needs the form key=value.");
        }

        if (!state.OverrideKeys.Add(key))
        {
            return Invariant($"--set {WebMessages.Clip(key)} is given twice.");
        }

        state.Overrides.Add(new RunOverride(key, value[(equals + 1)..]));
        return null;
    }

    /// <summary>The combination rules, in the order of the usage table.</summary>
    /// <param name="state">The options.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Combinations(State state)
    {
        if (state.Parameters.Count > 0 && state.ParamsFile is not null)
        {
            return "--param and --params-file cannot be combined.";
        }

        if (state.Attach && state.Standalone)
        {
            return "--attach and --standalone cannot be combined.";
        }

        if (state.Overrides.Count > 0 && state.Attach)
        {
            return "--set applies to a standalone run only; drop --attach or --set.";
        }

        return state.TokenStdin && state.Standalone
            ? "--token-stdin applies to an attach only; drop --standalone or --token-stdin."
            : null;
    }

    /// <summary>Whether a text is 64 lowercase hexadecimal characters.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for a hash.</returns>
    private static bool _IsHash(string text) => text.Length == 64 && text.All(static c => char.IsAsciiDigit(c)
        || c is >= 'a' and <= 'f');

    #endregion

    /// <summary>The options of one verb parse.</summary>
    private sealed class State
    {
        /// <summary>Flags and single options seen.</summary>
        internal HashSet<string> Seen { get; } = new(StringComparer.Ordinal);

        /// <summary>The --param names.</summary>
        internal HashSet<string> ParameterNames { get; } = new(StringComparer.Ordinal);

        /// <summary>The --set keys.</summary>
        internal HashSet<string> OverrideKeys { get; } = new(StringComparer.Ordinal);

        /// <summary>The --param pairs in order.</summary>
        internal List<KeyValuePair<string, string>> Parameters { get; } = [];

        /// <summary>The --set values in order.</summary>
        internal List<RunOverride> Overrides { get; } = [];

        /// <summary>The command name.</summary>
        internal string? Command { get; set; }

        /// <summary>The hash of license accept.</summary>
        internal string? Hash { get; set; }

        /// <summary>--settings-path.</summary>
        internal string? SettingsPath { get; set; }

        /// <summary>--profile.</summary>
        internal string? Profile { get; set; }

        /// <summary>--params-file.</summary>
        internal string? ParamsFile { get; set; }

        /// <summary>--target.</summary>
        internal string? Target { get; set; }

        /// <summary>--json.</summary>
        internal bool Json { get; set; }

        /// <summary>--yes.</summary>
        internal bool Yes { get; set; }

        /// <summary>--dry-run.</summary>
        internal bool DryRun { get; set; }

        /// <summary>--attach.</summary>
        internal bool Attach { get; set; }

        /// <summary>--standalone.</summary>
        internal bool Standalone { get; set; }

        /// <summary>--token-stdin.</summary>
        internal bool TokenStdin { get; set; }
    }
}
