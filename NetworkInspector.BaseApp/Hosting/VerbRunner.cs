// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Runs one command-line verb against the running instance (attached) or a core of its own
/// (standalone).</summary>
/// <remarks>Only results go to standard output; sentences go to standard error. Exit codes: 0 done (including an
/// orderly first stop
/// signal), 1 any command error or no instance for --attach, 2 usage, 130 forced second stop signal. Not thread-safe:
/// one call per
/// process. Related: <see cref="AttachRecords"/> (how an instance is found), <see cref="VerbLineParser"/> (the
/// grammar),
/// <see cref="AppStop"/> (two-stage stop handling).</remarks>
internal static class VerbRunner
{
    #region Dispatch and lifecycle

    /// <summary>The longest token read from standard input (format fact: a token is 43 characters).</summary>
    private const int _MaxToken = 128;

    /// <summary>The sentence of a 401 without a token from standard input.</summary>
    /// <remarks>Sync: CliAttachJourneyTests.TokenOnNeedsStandardInputToken (asserts the sentence).</remarks>
    internal const string TokenRequiredSentence = "Access token required: pass it on standard input with --token-stdin";

    /// <summary>Runs the verb under two-stage stop handling and returns the exit code.</summary>
    /// <param name="identity">The application.</param>
    /// <param name="commandLine">The parsed command line of a verb form.</param>
    /// <param name="core">The core builder (composed only for a standalone call).</param>
    /// <param name="web">The registrations.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>0, 1, 2, or 130.</returns>
    public static async Task<int> RunAsync(ApplicationIdentity identity, CommandLine commandLine, CoreBuilder core,
        WebRegistrations web,
        HostSeams seams, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(web);
        ArgumentNullException.ThrowIfNull(seams);
        VerbOptions call = commandLine.Call
            ?? throw new InvalidOperationException("A verb form carries its options.");

        // 1. Settings folder and 2. mode: attach to exactly one live instance, else standalone.
        string folder = commandLine.Start.SettingsPath is { } given
            ? Path.GetFullPath(given)
            : core.SettingsFolder ?? identity.DefaultSettingsFolder();
        IReadOnlyList<AttachRecord> live = call.Mode == AttachMode.Standalone
            ? []
            : AttachRecords.FindLive(identity, folder, seams.AttachFolder);
        if (call.Mode == AttachMode.Attach && live.Count != 1)
        {
            await seams.Error.WriteLineAsync(live.Count == 0
                ? Invariant($"No running {identity.DisplayName} found for settings folder {folder}.")
                : Invariant($"{live.Count} running {identity.DisplayName} instances use settings folder {folder}; stop all but one or run with --standalone."))
                .ConfigureAwait(false);
            return ExitCodes.Failed;
        }

        bool attach = live.Count == 1 && call.Mode != AttachMode.Standalone;
        if (attach && commandLine.Start.RunOverrides.Count > 0)
        {
            await seams.Error.WriteLineAsync("--set applies to a standalone run only, and an instance runs for this settings folder; drop --set.")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        // 3. Wrap channel setup, dispatch, and disposal in AppStop so 1st Ctrl+C shuts down cleanly (0) and 2nd Ctrl+C
        // ends at once (130).
        AppStop stop = AppStop.Create(seams, identity.DisplayName, cancellationToken);
        web.Stop = stop;
        return await stop.UntilEndAsync(_RunWithStopAsync(identity, commandLine, call, folder, attach, live, core, web,
            seams, stop))
            .ConfigureAwait(false);
    }

    /// <summary>Opens the verb channel under <paramref name="stop"/>, dispatches the verb, and disposes
    /// <paramref name="stop"/> after cleanup.</summary>
    /// <param name="identity">The application.</param>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="call">The verb options.</param>
    /// <param name="folder">Resolved settings folder path.</param>
    /// <param name="attach">Whether the call attaches to a running server.</param>
    /// <param name="live">Discovered live attach records.</param>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The web registrations.</param>
    /// <param name="seams">The host seams.</param>
    /// <param name="stop">The stop coordinator of this verb run.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _RunWithStopAsync(ApplicationIdentity identity, CommandLine commandLine,
        VerbOptions call, string folder,
        bool attach, IReadOnlyList<AttachRecord> live, CoreBuilder core, WebRegistrations web, HostSeams seams,
            AppStop stop)
    {
        using (stop)
        {
            (IVerbChannel? channel, bool cancelledStart) = attach
                ? await _AttachAsync(live[0], call, seams, stop).ConfigureAwait(false)
                : await _StandaloneAsync(core, web, seams, stop).ConfigureAwait(false);
            if (cancelledStart)
            {
                return ExitCodes.Done;
            }

            if (channel is null)
            {
                return ExitCodes.Failed;
            }

            await using (channel.ConfigureAwait(false))
            {
                stop.SetActivity(_VerbStep(commandLine.Verb, call));
                try
                {
                    return await _DispatchAsync(identity, commandLine, call, channel, seams, stop).ConfigureAwait(
                        false);
                }
                catch (OperationCanceledException) when (stop.Token.IsCancellationRequested)
                {
                    return ExitCodes.Done;
                }
                catch (AttachedCallException exception)
                {
                    await seams.Error.WriteLineAsync(exception.Failure == AttachedFailure.TokenRejected
                        ? "The access token was not accepted."
                        : TokenRequiredSentence).ConfigureAwait(false);
                    return ExitCodes.Failed;
                }
                catch (HttpRequestException exception)
                {
                    string address = channel is AttachedChannel attached
                        ? attached.Address.AbsoluteUri
                        : folder;
                    await seams.Error.WriteLineAsync(Invariant($"{identity.DisplayName} at {address} did not answer: {exception.Message}"))
                        .ConfigureAwait(false);
                    return ExitCodes.Failed;
                }
                finally
                {
                    // Clear the verb step before channel disposal so StandaloneChannel's ShutdownProgress names closing
                    // steps.
                    stop.SetActivity(null);
                }
            }
        }
    }

    /// <summary>Names the active verb step for waiting and forced-end messages while a verb executes.</summary>
    /// <param name="verb">The verb kind.</param>
    /// <param name="call">The verb options.</param>
    /// <returns>Human-readable activity phrase.</returns>
    private static string _VerbStep(CommandLineVerb verb, VerbOptions call) => verb switch
    {
        CommandLineVerb.Run => Invariant($"running {_SafeStepCommandName(call.Command)}"),
        CommandLineVerb.CommandHelp => "reading the command catalog",
        CommandLineVerb.LicenseShow => "reading licenses",
        _ => "accepting licenses",
    };

    /// <summary>Sanitizes and bounds a CLI-supplied command name before echoing it in a stop sentence on standard
    /// error.</summary>
    /// <param name="command">Raw command word from <see cref="VerbOptions.Command"/>.</param>
    /// <returns>Control-character-free, length-bounded command label.</returns>
    private static string _SafeStepCommandName(string? command)
    {
        if (string.IsNullOrEmpty(command))
        {
            return "command";
        }

        // Security: threat — terminal escape or newline injection on stderr via an untrusted CLI argument before
        // pipeline validation.
        // Mitigation — clip to WebMessages echo length and replace C0/DEL/C1 control characters with spaces.
        // Rejected — raw interpolation of call.Command. Residual risk — printable characters still appear as typed.
        string clipped = WebMessages.Clip(command);
        foreach (char ch in clipped)
        {
            if (char.IsControl(ch))
            {
                return string.Create(clipped.Length, clipped, static (span, src) =>
                {
                    for (int i = 0; i < src.Length; i++)
                    {
                        span[i] = char.IsControl(src[i])
                            ? ' '
                            : src[i];
                    }
                });
            }
        }

        return clipped;
    }

    /// <summary>The attached channel; with <c>--token-stdin</c> the token is read once from standard input
    /// first.</summary>
    /// <param name="record">The instance.</param>
    /// <param name="call">The verb options.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator; in attached mode no composition is attached, so stopping cancels only
    /// the client call.</param>
    /// <returns>The channel (or null on failure/cancellation) and whether start was cancelled cleanly.</returns>
    /// <remarks>Security: threat — the token in a place that other processes or later readers see (argument list,
    /// environment,
    /// shell history, record file). Mitigation — standard input only, one line, once; never echoed, logged, or written.
    /// Rejected —
    /// <c>--token &lt;value&gt;</c> and an environment variable. Residual risk — the process that pipes the token knows
    /// it, as it
    /// must. Without <c>--token-stdin</c> standard input is never read.</remarks>
    private static async Task<(IVerbChannel? Channel, bool CancelledStart)> _AttachAsync(AttachRecord record,
        VerbOptions call, HostSeams seams,
        AppStop stop)
    {
        string? token = null;
        if (call.TokenStdin)
        {
            stop.SetActivity("reading the access token");
            try
            {
                (token, string? problem) = await ReadTokenAsync(seams.Input, stop.Token).ConfigureAwait(false);
                if (problem is not null)
                {
                    await seams.Error.WriteLineAsync(problem).ConfigureAwait(false);
                    return (null, false);
                }
            }
            catch (OperationCanceledException) when (stop.Token.IsCancellationRequested)
            {
                return (null, true);
            }
            finally
            {
                stop.SetActivity(null);
            }
        }

        return (new AttachedChannel(record.Address, token), false);
    }

    /// <summary>Reads one line of standard input as the token: at most 128 characters, a trailing carriage return
    /// dropped.</summary>
    /// <param name="input">Standard input.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The token, or the problem sentence.</returns>
    internal static async Task<(string? Token, string? Problem)> ReadTokenAsync(TextReader input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        StringBuilder token = new(64);
        char[] one = new char[1];
        while (await input.ReadAsync(one.AsMemory(), cancellationToken).ConfigureAwait(false) == 1 && one[0] != '\n')
        {
            if (token.Length == _MaxToken)
            {
                return (null, Invariant($"The token on standard input is longer than {_MaxToken} characters."));
            }

            _ = token.Append(one[0]);
        }

        if (token.Length > 0 && token[^1] == '\r')
        {
            token.Length--;
        }

        return token.Length == 0
            ? (null, "Standard input held no access token.")
            : (token.ToString(), null);
    }

    /// <summary>Composes a core of its own for this call (mode Tool), starting plugins when the gate is open.</summary>
    /// <param name="core">The core builder.</param>
    /// <param name="web">The registrations.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The channel (or null on failure/cancellation) and whether start was cancelled cleanly.</returns>
    private static async Task<(IVerbChannel? Channel, bool CancelledStart)> _StandaloneAsync(CoreBuilder core,
        WebRegistrations web, HostSeams seams,
        AppStop stop)
    {
        stop.SetActivity("starting");
        CoreStartResult start = await core.BuildAsync(stop.Token).ConfigureAwait(false);
        if (start.Composition is not { } composition)
        {
            stop.SetActivity(null);
            if (start.ExitCode == ExitCodes.Done && start.Problem is null)
            {
                return (null, true);
            }

            if (start.Problem is not null)
            {
                await seams.Error.WriteLineAsync(start.Problem).ConfigureAwait(false);
            }

            return (null, false);
        }

        stop.Attach(composition);
        web.Composition = composition;
        if (composition.Licenses.State is LicenseGateState.Accepted or LicenseGateState.AcceptedThisRunOnly)
        {
            stop.SetActivity("starting plugins");
            try
            {
                await composition.StartPluginsWhenAcceptedAsync(stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.Token.IsCancellationRequested)
            {
                stop.SetActivity(null);
                await composition.DisposeAsync().ConfigureAwait(false);
                return (null, true);
            }
        }

        stop.SetActivity(null);

        // The standalone call runs plugin code like a started application: an unhandled fault is named the same way.
        UnhandledExceptionReporter reporter = new(seams.Error, composition.Log, seams.Time, static _ => null);
        AgentCommandRunner runner = new(composition, new());
        return (new StandaloneChannel(composition, runner, reporter), false);
    }

    /// <summary>Runs the verb on a channel.</summary>
    /// <param name="identity">The application.</param>
    /// <param name="commandLine">The command line.</param>
    /// <param name="call">The verb options.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _DispatchAsync(ApplicationIdentity identity, CommandLine commandLine,
        VerbOptions call, IVerbChannel channel,
        HostSeams seams, AppStop stop) => commandLine.Verb switch
        {
            CommandLineVerb.Run => await _RunAsync(call, channel, seams, stop).ConfigureAwait(false),
            CommandLineVerb.CommandHelp => await _HelpAsync(identity, call, channel, seams, stop).ConfigureAwait(false),
            CommandLineVerb.LicenseShow => await _LicenseShowAsync(call, channel, seams, stop).ConfigureAwait(false),
            _ => await _LicenseAcceptAsync(call, channel, seams, stop).ConfigureAwait(false),
        };

    #endregion

    #region Verbs

    /// <summary><c>run</c>: parameters from --param (by the descriptor's schema) or --params-file, then the
    /// command.</summary>
    /// <param name="call">The verb options.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _RunAsync(VerbOptions call, IVerbChannel channel, HostSeams seams, AppStop stop)
    {
        string name = call.Command!; // Non-null: the parser requires a command name for run.
        CommandCallOptions options = new(call.Target, call.DryRun, call.Yes);
        VerbAnswer answer;
        if (call.ParamsFile is { } file)
        {
            answer = await channel.RunFileAsync(name, file, options, stop.Token).ConfigureAwait(false);
        }
        else
        {
            byte[] parameters = "{}"u8.ToArray();
            if (call.Parameters.Count > 0)
            {
                VerbAnswer described = await _DescribeAsync(channel, name, stop.Token).ConfigureAwait(false);
                if (!described.Ok)
                {
                    return await _FailOrStoppedAsync(seams, described, stop).ConfigureAwait(false);
                }

                using JsonDocument descriptor = JsonDocument.Parse(described.ResultJson!);
                parameters = ParameterText.Write(descriptor.RootElement.GetProperty("parametersSchemaJson").GetString()!, call.Parameters);
            }

            answer = await channel.RunAsync(name, parameters, options, stop.Token).ConfigureAwait(false);
        }

        return await _ResultAsync(seams, answer, call.Json, stop).ConfigureAwait(false);
    }

    /// <summary><c>help</c>: the usage and every command, or one command with its parameters and examples.</summary>
    /// <param name="identity">The application.</param>
    /// <param name="call">The verb options.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _HelpAsync(ApplicationIdentity identity, VerbOptions call, IVerbChannel channel,
        HostSeams seams,
        AppStop stop)
    {
        if (call.Command is null)
        {
            VerbAnswer all = await channel.RunAsync("commands.search", "{\"text\":\"\",\"max\":2147483647}"u8.ToArray(), new(), stop.Token)
                .ConfigureAwait(false);
            if (!all.Ok)
            {
                return await _FailOrStoppedAsync(seams, all, stop).ConfigureAwait(false);
            }

            using JsonDocument catalog = JsonDocument.Parse(all.ResultJson!);
            StringBuilder text = new(CommandLineParser.Usage(identity));
            _ = text.Append(Invariant($"\nCommands of {identity.DisplayName}:\n"));
            foreach (JsonElement command in catalog.RootElement.GetProperty("commands").EnumerateArray())
            {
                _ = text.Append(Invariant(
                    $"  {command.GetProperty("name").GetString()}  {command.GetProperty("description").GetString()}\n"));
            }

            await seams.Output.WriteAsync(text.ToString()).ConfigureAwait(false);
            await seams.Output.FlushAsync(stop.Token).ConfigureAwait(false);
            return ExitCodes.Done;
        }

        VerbAnswer described = await _DescribeAsync(channel, call.Command, stop.Token).ConfigureAwait(false);
        if (!described.Ok)
        {
            return await _FailOrStoppedAsync(seams, described, stop).ConfigureAwait(false);
        }

        using JsonDocument descriptor = JsonDocument.Parse(described.ResultJson!);
        await seams.Output.WriteAsync(DescribeText(CommandLineParser.ExecutableName(identity), descriptor.RootElement))
            .ConfigureAwait(false);
        await seams.Output.FlushAsync(stop.Token).ConfigureAwait(false);
        return ExitCodes.Done;
    }

    /// <summary>The text of <c>help &lt;command&gt;</c>.</summary>
    /// <param name="exe">The executable name.</param>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The text, ending with a line break.</returns>
    internal static string DescribeText(string exe, JsonElement descriptor)
    {
        string name = descriptor.GetProperty("name").GetString()!;
        StringBuilder text = new();
        _ = text.Append(Invariant(
            $"{name} ({descriptor.GetProperty("kind").GetString()})\n{descriptor.GetProperty("description").GetString()}\n"));
        if (descriptor.TryGetProperty("targetKind", out JsonElement target) && target.ValueKind == JsonValueKind.String)
        {
            _ = text.Append(Invariant($"Target: {target.GetString()}\n"));
        }

        bool before = descriptor.GetProperty("reachableBeforeAcceptance").GetBoolean();
        _ = text.Append(Invariant($"Reachable before the licenses are accepted: {(before ? "yes" : "no")}\n"));

        // Parameters: one line per property of the schema, with its type and whether it is required.
        using JsonDocument schema = JsonDocument.Parse(descriptor.GetProperty("parametersSchemaJson").GetString()!);
        HashSet<string> required = schema.RootElement.TryGetProperty("required", out JsonElement list)
            ? [.. list.EnumerateArray().Select(static item => item.GetString()!)]
            : [];
        _ = text.Append("Parameters:\n");
        if (schema.RootElement.TryGetProperty("properties", out JsonElement properties))
        {
            foreach (JsonProperty property in properties.EnumerateObject())
            {
                string type = property.Value.TryGetProperty("type", out JsonElement kind)
                    ? kind.ValueKind == JsonValueKind.Array
                        ? string.Join('|', kind.EnumerateArray().Select(static item => item.GetString()))
                        : kind.GetString()!
                    : "any";
                _ = text.Append(Invariant(
                    $"  {property.Name}  {type}{(required.Contains(property.Name) ? "  required" : string.Empty)}\n"));
            }
        }

        // Examples with the equivalent command line.
        _ = text.Append("Examples:\n");
        foreach (JsonElement example in descriptor.GetProperty("examples").EnumerateArray())
        {
            string json = example.GetProperty("parametersJson").GetString()!;
            _ = text.Append(Invariant(
                $"  {example.GetProperty("title").GetString()}: {json}\n    {exe} run {name}{_ParamArguments(json)}\n"));
        }

        return text.ToString();
    }

    /// <summary>The <c>--param</c> arguments of an example: one per top-level member, objects and arrays as raw
    /// JSON.</summary>
    /// <param name="json">The example parameters.</param>
    /// <returns>The arguments with a leading space each.</returns>
    private static string _ParamArguments(string json)
    {
        using JsonDocument parameters = JsonDocument.Parse(json);
        StringBuilder text = new();
        foreach (JsonProperty member in parameters.RootElement.EnumerateObject())
        {
            string value = member.Value.ValueKind == JsonValueKind.String
                ? member.Value.GetString()!
                : member.Value.GetRawText();
            _ = text.Append(Invariant($" --param {member.Name}={value}"));
        }

        return text.ToString();
    }

    /// <summary><c>license show</c>: every page of <c>license.read</c>, as text or one JSON object.</summary>
    /// <param name="call">The verb options.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _LicenseShowAsync(VerbOptions call, IVerbChannel channel, HostSeams seams,
        AppStop stop)
    {
        List<JsonElement> entries = [];
        string? cursor = null;
        string hash = string.Empty;
        string state = string.Empty;
        string hashShort = string.Empty;
        do
        {
            byte[] parameters = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string?> { ["cursor"] = cursor });
            VerbAnswer page = await channel.RunAsync("license.read", parameters, new(), stop.Token).ConfigureAwait(false);
            if (!page.Ok)
            {
                return await _FailOrStoppedAsync(seams, page, stop).ConfigureAwait(false);
            }

            using JsonDocument read = JsonDocument.Parse(page.ResultJson!);
            hash = read.RootElement.GetProperty("hash").GetString()!;
            hashShort = read.RootElement.GetProperty("hashShort").GetString()!;
            state = read.RootElement.GetProperty("state").GetString()!;
            entries.AddRange(read.RootElement.GetProperty("entries").EnumerateArray().Select(static entry => entry.Clone()));
            cursor = read.RootElement.GetProperty("cursor").GetString();
        }
        while (cursor is not null);

        if (call.Json)
        {
            string json = JsonSerializer.Serialize(new Dictionary<string, object> { ["hash"] = hash, ["state"] = state, ["entries"] =
                entries });
            VerbOutput.WriteResult(seams.Output, json, compact: true);
            return ExitCodes.Done;
        }

        StringBuilder text = new(Invariant($"hash {hashShort}\nstate {state}\n"));
        foreach (JsonElement entry in entries)
        {
            _ = text.Append(Invariant(
                $"{entry.GetProperty("kind").GetString()}  {entry.GetProperty("name").GetString()} "));
            _ = text.Append(Invariant(
                $"{entry.GetProperty("version").GetString()}  {entry.GetProperty("license").GetString()}  "));
            _ = text.Append(Invariant($"{entry.GetProperty("holder").GetString()}\n"));
        }

        await seams.Output.WriteAsync(text.ToString()).ConfigureAwait(false);
        await seams.Output.FlushAsync(stop.Token).ConfigureAwait(false);
        return ExitCodes.Done;
    }

    /// <summary><c>license accept &lt;hash&gt;</c>.</summary>
    /// <param name="call">The verb options.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="seams">The seams.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _LicenseAcceptAsync(VerbOptions call, IVerbChannel channel, HostSeams seams,
        AppStop stop)
    {
        string hash = call.Hash!; // Non-null: the parser requires the hash for license accept.
        byte[] parameters = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["hash"] = hash });
        VerbAnswer answer = await channel.RunAsync("license.accept", parameters, new(), stop.Token).ConfigureAwait(false);
        if (!answer.Ok)
        {
            return await _FailOrStoppedAsync(seams, answer, stop).ConfigureAwait(false);
        }

        await seams.Output.WriteLineAsync(Invariant($"Accepted {LicenseHash.Short(hash)}")).ConfigureAwait(false);
        await seams.Output.FlushAsync(stop.Token).ConfigureAwait(false);
        return ExitCodes.Done;
    }

    #endregion

    #region Pieces

    /// <summary>Describes one command through the channel.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="name">The command.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The descriptor answer.</returns>
    private static Task<VerbAnswer> _DescribeAsync(IVerbChannel channel, string name,
        CancellationToken cancellationToken) =>
        channel.RunAsync("commands.describe", JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["name"] = name }), new(),
            cancellationToken);

    /// <summary>Writes a result or handles a failed/stopped answer.</summary>
    /// <param name="seams">The seams.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="json">--json.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _ResultAsync(HostSeams seams, VerbAnswer answer, bool json, AppStop stop)
    {
        if (!answer.Ok)
        {
            return await _FailOrStoppedAsync(seams, answer, stop).ConfigureAwait(false);
        }

        VerbOutput.WriteResult(seams.Output, answer.ResultJson ?? "null", json);
        return ExitCodes.Done;
    }

    /// <summary>Returns <see cref="ExitCodes.Done"/> silently when <paramref name="stop"/> cancelled the command,
    /// otherwise writes the error line.</summary>
    /// <param name="seams">The seams.</param>
    /// <param name="answer">The failed answer.</param>
    /// <param name="stop">The stop coordinator.</param>
    /// <returns><see cref="ExitCodes.Done"/> on a stop-cancelled command; <see cref="ExitCodes.Failed"/>
    /// otherwise.</returns>
    private static async Task<int> _FailOrStoppedAsync(HostSeams seams, VerbAnswer answer, AppStop stop)
    {
        if (stop.Token.IsCancellationRequested && answer.Error?.Code == CommandErrorCode.Cancelled)
        {
            return ExitCodes.Done;
        }

        await seams.Error.WriteLineAsync(VerbOutput.ErrorLine(answer.Error ?? new CommandError(CommandErrorCode.Failed,
            "The command returned no answer.")))
            .ConfigureAwait(false);
        return ExitCodes.Failed;
    }

    #endregion
}
