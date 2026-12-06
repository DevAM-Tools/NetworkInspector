// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>Runs typed commands; the pipeline implements it, and handlers that run other commands receive it.</summary>
public interface ICommandRunner
{
    /// <summary>Runs a typed command through every check of the pipeline.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered definition object.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="origin">Where the command comes from.</param>
    /// <param name="options">Target, dry run, confirm.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    ValueTask<CommandResult<TResult>> RunAsync<TParameters, TResult>(CommandDefinition<TParameters, TResult> command,
        TParameters parameters,
        CommandOrigin origin, CommandCallOptions options, CancellationToken cancellationToken)
        where TParameters : class
        where TResult : class;
}

/// <summary>The answer of a command run from JSON.</summary>
/// <param name="Ok">Whether the command succeeded.</param>
/// <param name="ResultJson">The result as compact JSON when ok.</param>
/// <param name="Error">The error when not ok.</param>
/// <param name="Sequence">The sequence number of the submission, as in the command log.</param>
public sealed record JsonCommandAnswer(bool Ok, string? ResultJson, CommandError? Error, long Sequence);

/// <summary>Whether commands that are not reachable before acceptance may run (the license gate implements
/// it).</summary>
internal interface ICommandGate
{
    /// <summary>Whether the licenses of this start are accepted.</summary>
    bool IsOpen { get; }
}

/// <summary>What the pipeline is built from.</summary>
/// <param name="Registry">The frozen command registry.</param>
/// <param name="Targets">The target instances.</param>
/// <param name="Messages">The hub.</param>
/// <param name="Gate">The license gate.</param>
/// <param name="Time">The clock of the log.</param>
/// <param name="QueuePerTarget">Live <c>commands.queuePerTarget</c>.</param>
/// <param name="ParametersSize">Live <c>commands.parametersSize</c>.</param>
/// <param name="LogEntries">Live <c>commands.logEntries</c>.</param>
/// <param name="LogEntrySize">Live <c>commands.logEntrySize</c>.</param>
/// <param name="Mode">How the application runs.</param>
/// <param name="Containment">The plugin seam (an application without plugins passes one that never saw a
/// plugin).</param>
/// <param name="Journal">The command journal; the pipeline binds itself to it for replays.</param>
/// <param name="DisplayName">The application's display name, for the sentence of a command that needs the running
/// application.</param>
internal sealed record CommandPipelineParts(CommandRegistry Registry, TargetRegistry Targets, MessageHub Messages,
    ICommandGate Gate,
    TimeProvider Time, Limit QueuePerTarget, Limit ParametersSize, Limit LogEntries, Limit LogEntrySize, StartMode Mode,
    PluginContainment Containment, CommandJournal Journal, string DisplayName);

/// <summary>One submission: its sequence number and the facts the log needs.</summary>
/// <param name="Sequence">The sequence number.</param>
/// <param name="Timestamp">The clock timestamp at submit.</param>
/// <param name="Time">The time of the submit.</param>
/// <param name="Name">The command name, clipped to 128 characters.</param>
/// <param name="Origin">Where it came from.</param>
/// <param name="Target">The target text as given.</param>
internal sealed record CommandSubmission(long Sequence, long Timestamp, DateTimeOffset Time, string Name,
    CommandOrigin Origin, string? Target);

/// <summary>
/// The one path of every command: name, origin, license gate, running application, size, strict parameters, validator,
/// target,
/// confirm, disabled plugin, then a read inline or a change on its serial queue; one log entry per submission.
/// Thread-safe: any number of callers; changing commands run one at a time per queue.
/// </summary>
/// <remarks>Architecture: docs/architecture.md § BaseApp.Core (the order of checks has its one home in
/// <c>_SubmitAsync</c>).</remarks>
/// <seealso cref="CommandRegistry"/>
/// <seealso cref="CommandLog"/>
public sealed class CommandPipeline : ICommandRunner
{
    #region State and construction

    /// <summary>Longest command name echoed in an answer or the log.</summary>
    private const int _MaxNameEcho = 128;

    /// <summary>The answer of a command the closed license gate refuses; a handler that narrows a reachable command
    /// reuses it.</summary>
    internal static CommandError LicenseNotAccepted { get; } = new(CommandErrorCode.LicenseNotAccepted,
        "Licenses are not accepted: read them with license.read, accept with license.accept, then retry.");

    /// <summary>The queue key of untargeted changing commands.</summary>
    internal const string AppQueue = "app";

    /// <summary>What the pipeline is built from.</summary>
    private readonly CommandPipelineParts _Parts;

    /// <summary>The serial queues.</summary>
    private readonly CommandQueues _Queues;

    /// <summary>The target check the queues run when they add a queue for a target; one delegate for the pipeline's
    /// life, so a
    /// dispatch allocates no closure.</summary>
    private readonly Func<TargetInstanceId, bool> _TargetExists;

    /// <summary>The last sequence number.</summary>
    private long _Sequence;

    /// <summary>Whether new commands are accepted; false after <see cref="CompleteAll"/>.</summary>
    private volatile bool _Accepting = true;

    /// <summary>Creates the pipeline over a frozen registry; the composition and the tests create it.</summary>
    /// <param name="parts">What the pipeline is built from.</param>
    internal CommandPipeline(CommandPipelineParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        _Parts = parts;
        _Queues = new CommandQueues(parts.Messages);
        _TargetExists = parts.Targets.Exists;
        Log = new CommandLog(parts.LogEntries, parts.Messages);
        parts.Targets.Removed += _Queues.Remove;
        parts.Journal.Bind(this);
    }

    /// <summary>The command journal: successful changing commands, and the replay of a journal file.</summary>
    public CommandJournal Journal => _Parts.Journal;

    /// <summary>The published catalog; republished when plugins commit.</summary>
    public CommandCatalog Catalog => _Parts.Registry.Catalog;

    /// <summary>The newest submissions.</summary>
    public CommandLog Log { get; }

    /// <summary>The commands waiting on a queue, for tests.</summary>
    /// <param name="key">The queue key.</param>
    /// <returns>The count.</returns>
    internal long WaitingOn(string key) => _Queues.WaitingOn(key);

    #endregion

    #region Entry points

    /// <summary>Runs a command from JSON: the agent surfaces, the command line, and replay use it.</summary>
    /// <param name="name">The command name (untrusted text).</param>
    /// <param name="utf8Parameters">The UTF-8 JSON parameters; empty counts as <c>{}</c>.</param>
    /// <param name="origin">Where the command comes from.</param>
    /// <param name="options">Target, dry run, confirm.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer; never throws for an expected failure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="options"/> is
    /// null.</exception>
    public ValueTask<JsonCommandAnswer> RunJsonAsync(string name, ReadOnlyMemory<byte> utf8Parameters,
        CommandOrigin origin,
        CommandCallOptions options, CancellationToken cancellationToken) =>
        RunJsonAsync(name, utf8Parameters, origin, CommandOrigins.None, options, cancellationToken);

    /// <summary>Runs a command from JSON on behalf of another caller (a replay line): the command must allow both
    /// <paramref name="origin"/> and every origin in <paramref name="onBehalfOf"/>.</summary>
    /// <param name="name">The command name (untrusted text).</param>
    /// <param name="utf8Parameters">The UTF-8 JSON parameters; empty counts as <c>{}</c>.</param>
    /// <param name="origin">Where the command comes from (<see cref="CommandOrigin.Replay"/> for a replay
    /// line).</param>
    /// <param name="onBehalfOf">The origin of whoever started the replay, or <see cref="CommandOrigins.None"/>.</param>
    /// <param name="options">Target, dry run, confirm.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer; never throws for an expected failure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="options"/> is
    /// null.</exception>
    /// <remarks>Security: a replay never runs a command its starter could not run. Threat: an agent replays a file of
    /// commands
    /// that are denied to agents (rotating the access token, for example), and each line would pass as origin Replay.
    /// Rejected:
    /// denying the replay to agents, which removes a use the requirement allows. Residual risk: none for the origin
    /// policy.</remarks>
    internal async ValueTask<JsonCommandAnswer> RunJsonAsync(string name, ReadOnlyMemory<byte> utf8Parameters,
        CommandOrigin origin,
        CommandOrigins onBehalfOf, CommandCallOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(options);
        CommandSubmission submission = _Begin(name, origin, options.Target);

        // Shutdown first: after CompleteAll nothing new is accepted.
        if (!_Accepting)
        {
            return _RefuseJson(submission, _ShuttingDown, ParameterLog.Whole(ParameterLog.NotRead(utf8Parameters
                .Length)));
        }

        // 1. Name. The name is untrusted text: clipped to 128 characters in the answer and the log.
        if (!_Parts.Registry.TryGet(name, out RegisteredCommand? command))
        {
            return _RefuseJson(submission, new CommandError(CommandErrorCode.UnknownCommand,
                Invariant($"Unknown command '{submission.Name}'. Search the commands with commands.search."), "name"), ParameterLog.Whole("null"));
        }

        // 2. Origin, 3. license gate, running application: decided before a byte of the parameters is parsed.
        if (_TryRefuseEarly(command.Definition, origin, onBehalfOf, out CommandError early))
        {
            // Security: the size first, as on the typed path. A body above commands.parametersSize is never parsed, not
            // even for
            // the log of a refusal, so agent.requestSize never bounds the parse work of a call that is refused anyway.
            ParameterLogText log = utf8Parameters.Length > _Parts.ParametersSize.Ceiling
                ? ParameterLog.Whole(ParameterLog.NotRead(utf8Parameters.Length))
                : ParameterLog.FromRaw(utf8Parameters.Span, command.SecretNames, _Parts.LogEntrySize);
            return _RefuseJson(submission, early, log);
        }

        // 4. Size, strict parameters, and the rest: in the typed part.
        return await command.RunJsonAsync(this, utf8Parameters, origin, options, submission, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public async ValueTask<CommandResult<TResult>> RunAsync<TParameters, TResult>(CommandDefinition<TParameters,
        TResult> command,
        TParameters parameters, CommandOrigin origin, CommandCallOptions options, CancellationToken cancellationToken)
        where TParameters : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(options);
        CommandSubmission submission = _Begin(command.Name, origin, options.Target);
        if (!_Accepting)
        {
            return _Refuse<TResult>(submission, _ShuttingDown, ParameterLog.Whole("null"));
        }

        // 1. Name by reference: a definition object that was never registered is unknown, whatever its name.
        if (!_Parts.Registry.TryGet(command, out RegisteredCommand? registered)
            || registered is not RegisteredCommand<TParameters, TResult> typed)
        {
            return _Refuse<TResult>(submission, new CommandError(CommandErrorCode.UnknownCommand,
                Invariant($"Unknown command '{submission.Name}'. Search the commands with commands.search."), "name"), ParameterLog.Whole("null"));
        }

        ParameterLogText parametersLog = ParameterLog.FromTyped(parameters, typed.Shape!, _Parts
            .LogEntrySize); // Non-null: prepared at freeze.
        if (_TryRefuseEarly(command, origin, CommandOrigins.None, out CommandError early))
        {
            return _Refuse<TResult>(submission, early, parametersLog);
        }

        return await _SubmitAsync(typed, parameters, origin, options, submission, parametersLog, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The typed part of a JSON call: size, strict read, then the shared checks; the answer as JSON.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered command.</param>
    /// <param name="utf8">The UTF-8 parameters.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="options">The call options.</param>
    /// <param name="submission">The submission.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The JSON answer.</returns>
    internal async ValueTask<JsonCommandAnswer> RunJsonTypedAsync<TParameters, TResult>(RegisteredCommand<TParameters,
        TResult> command,
        ReadOnlyMemory<byte> utf8, CommandOrigin origin, CommandCallOptions options, CommandSubmission submission,
            CancellationToken cancellationToken)
        where TParameters : class
        where TResult : class
    {
        // 4. Size before any parsing: the body is never read when it passes commands.parametersSize.
        if (utf8.Length > _Parts.ParametersSize.Ceiling)
        {
            CommandError tooLarge = new(CommandErrorCode.LimitExceeded, BaseAppLimits.HitMessage(_Parts.ParametersSize,
                Invariant($"The parameters are {_Parts.ParametersSize.Definition.Format(LimitValue.Of(utf8.Length))}")), "parameters");
            return _RefuseJson(submission, tooLarge, ParameterLog.Whole(ParameterLog.NotRead(utf8.Length)));
        }

        // 5. Strict parameters. Security: the answer never carries a serializer message; a converter fault goes to
        // the hub.
        ParameterShape<TParameters> shape = command.Shape!; // Non-null: prepared at freeze.
        if (!StrictParameters.TryRead(utf8.Span, shape, command.Definition.Name, out TParameters? parameters,
            out CommandError invalid, out Exception? fault))
        {
            if (fault is not null)
            {
                _Parts.Messages.Emit(MessageType.Error, command.Owner,
                    Invariant($"The parameters of {command.Definition.Name} could not be read: {SafeExceptionText.Message(fault)}"), fault);
            }

            return _RefuseJson(submission, invalid, ParameterLog.FromRaw(utf8.Span, command.SecretNames, _Parts
                .LogEntrySize));
        }

        ParameterLogText parametersLog = ParameterLog.FromTyped(parameters, shape, _Parts.LogEntrySize);
        CommandResult<TResult> result = await _SubmitAsync(command, parameters, origin, options, submission,
            parametersLog, cancellationToken)
            .ConfigureAwait(false);
        return result.IsOk
            ? new JsonCommandAnswer(true, JsonSerializer.Serialize(result.Value, command.ResultInfo), null, submission
                .Sequence)
            : new JsonCommandAnswer(false, null, result.Error, submission.Sequence);
    }

    /// <summary>Whether JSON parameters of a command hold the secret mask <c>***</c> in a secret member, as the journal
    /// writes
    /// them; a replay stops at such a line instead of storing the mask as the secret.</summary>
    /// <param name="name">The command name; an unknown name holds no secret.</param>
    /// <param name="utf8Parameters">The parameters as one JSON object.</param>
    /// <param name="member">The first masked secret member when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a top-level secret member holds exactly the mask.</returns>
    /// <remarks>Cost: one forward read of the parameters, only for commands that declare a secret. Broken JSON answers
    /// <see langword="false"/>: the strict read of the run refuses it with its own sentence.</remarks>
    internal bool HasMaskedSecret(string name, ReadOnlySpan<byte> utf8Parameters, [NotNullWhen(
        true)] out string? member)
    {
        member = null;
        if (!_Parts.Registry.TryGet(name, out RegisteredCommand? command) || command.SecretNames.Count == 0)
        {
            return false;
        }

        Utf8JsonReader reader = new(utf8Parameters, new JsonReaderOptions { MaxDepth = BaseJson.MaxDepth });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
                {
                    continue;
                }

                string property = reader.GetString()!; // Non-null: a property name token always has text.
                if (reader.Read() && reader.TokenType == JsonTokenType.String && command.SecretNames.Contains(property)
                    && reader.ValueTextEquals(BaseJson.SecretMask))
                {
                    member = property;
                    return true;
                }
            }
        }
        catch (JsonException)
        {
            // Broken JSON holds no masked secret here; the strict read of the run answers InvalidParameters for it.
            return false;
        }

        return false;
    }

    /// <summary>Stops accepting commands and answers every queued one; running handlers finish (shutdown stage
    /// 1).</summary>
    internal void CompleteAll()
    {
        _Accepting = false;
        _Queues.CompleteAll();
    }

    #endregion

    #region Checks

    /// <summary>The answer of a call after <see cref="CompleteAll"/>.</summary>
    private static readonly CommandError _ShuttingDown = new(CommandErrorCode.InvalidState, "The application is shutting down; the command did not run.");

    /// <summary>The checks that need no parameters: origin, license gate, running application.</summary>
    /// <param name="definition">The declaration.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="onBehalfOf">The origin of whoever started a replay, or none.</param>
    /// <param name="error">The first failing check.</param>
    /// <returns><see langword="true"/> when the command is refused.</returns>
    private bool _TryRefuseEarly(CommandDefinition definition, CommandOrigin origin, CommandOrigins onBehalfOf,
        out CommandError error)
    {
        if ((definition.DeniedOrigins & FlagOf(origin)) != 0)
        {
            // The origin as agents write it (rest, mcp, cli, ui, replay), and where the command can be done instead.
            string text = JsonNamingPolicy.CamelCase.ConvertName(origin.ToString());
            error = new CommandError(CommandErrorCode.NotAllowed,
                Invariant($"{definition.Name} is not allowed from origin {text}: it can only be done in {definition.DeniedHint}."));
            return true;
        }

        if ((definition.DeniedOrigins & onBehalfOf) != 0)
        {
            error = new CommandError(CommandErrorCode.NotAllowed,
                Invariant($"{definition.Name} is not allowed in a replay started from {onBehalfOf}; use {definition.DeniedHint}."));
            return true;
        }

        if (!definition.ReachableBeforeAcceptance && !_Parts.Gate.IsOpen)
        {
            error = LicenseNotAccepted;
            return true;
        }

        if (definition.NeedsRunningApplication && _Parts.Mode == StartMode.Tool)
        {
            error = new CommandError(CommandErrorCode.InvalidState,
                Invariant($"{definition.Name} needs a running {_Parts.DisplayName}; start it and repeat the command there (attach)."));
            return true;
        }

        error = default;
        return false;
    }

    /// <summary>
    /// The shared part of every call, after the parameters are known. Order of checks, one home: validator → target →
    /// confirm and dry run → disabled plugin → dispatch (a read inline, a change on its queue). Every path ends in one
    /// log entry.
    /// </summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="options">The call options.</param>
    /// <param name="submission">The submission.</param>
    /// <param name="parametersLog">The parameters text of the log entry.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The answer.</returns>
    private async ValueTask<CommandResult<TResult>> _SubmitAsync<TParameters, TResult>(RegisteredCommand<TParameters,
        TResult> command,
        TParameters parameters, CommandOrigin origin, CommandCallOptions options, CommandSubmission submission,
            ParameterLogText parametersLog,
        CancellationToken cancellationToken)
        where TParameters : class
        where TResult : class
    {
        CommandDefinition definition = command.Definition;

        // Validator: a plugin's validator is plugin code and runs bounded.
        CommandError? refusal = await _ValidateAsync(command, parameters).ConfigureAwait(false);

        // Target.
        TargetInstanceId? target = null;
        if (refusal is null)
        {
            refusal = _CheckTarget(definition, options.Target, out target);
        }

        // Confirm and dry run: agents confirm a destructive command; the UI confirms with its own popup.
        if (refusal is null && definition.Kind == CommandKind.Destructive && origin != CommandOrigin.Ui && !options
            .Confirm && !options.DryRun)
        {
            refusal = new CommandError(CommandErrorCode.InvalidParameters,
                Invariant($"{definition.Name} removes data: repeat it with confirm true, or with dryRun true to see what it would do."), "confirm");
        }

        if (refusal is null && options.DryRun && !definition.SupportsDryRun)
        {
            refusal = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{definition.Name} offers no dry run."), "dryRun");
        }

        // Disabled plugin: answered, never queued, never reported again.
        if (refusal is null && command.PluginName is { } plugin && _Parts.Containment.IsDisabled(plugin,
            out string? disabledText))
        {
            refusal = new CommandError(CommandErrorCode.Failed, disabledText);
        }

        if (refusal is { } error)
        {
            return _Refuse<TResult>(submission, error, parametersLog);
        }

        CommandContext context = new(origin, target, options.DryRun, options.Confirm || origin == CommandOrigin.Ui,
            submission.Sequence,
            cancellationToken, options.ViaHttp);
        CommandResult<TResult> result = await _DispatchAsync(command, parameters, context).ConfigureAwait(false);
        _Finish(submission, result.IsOk, result.Error, parametersLog);
        return result;
    }

    /// <summary>Runs the validator of a command.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal, or null.</returns>
    private async ValueTask<CommandError?> _ValidateAsync<TParameters, TResult>(RegisteredCommand<TParameters,
        TResult> command, TParameters parameters)
        where TParameters : class
        where TResult : class
    {
        if (command.Typed.Validate is not { } validate)
        {
            return null;
        }

        string name = command.Definition.Name;
        if (command.PluginName is { } plugin)
        {
            if (_Parts.Containment.IsDisabled(plugin, out string? disabledText))
            {
                return new CommandError(CommandErrorCode.Failed, disabledText);
            }

            PluginCallResult<CommandError?> call = await _Parts.Containment.RunAsync(plugin, Invariant($"{name} validator"), () =>
                validate(parameters))
                .ConfigureAwait(false);
            return call.Succeeded
                ? call.Value
                : _Parts.Containment.FailureOf(name, plugin, call.Refused, call.TimedOut, call.Reason);
        }

        // Catch everything: a validator of the base or the application that throws is a bug, answered like a handler
        // bug.
        try
        {
            return validate(parameters);
        }
        catch (Exception exception)
        {
            _Parts.Messages.Emit(MessageType.Error, command.Owner, Invariant(
                $"{name} failed: {SafeExceptionText.Message(exception)}"), exception);
            return new CommandError(CommandErrorCode.Failed, Invariant($"{name} failed: see the Messages page"));
        }
    }

    /// <summary>Checks the target of a call against the declaration.</summary>
    /// <param name="definition">The declaration.</param>
    /// <param name="text">The target text, or null.</param>
    /// <param name="target">The parsed target.</param>
    /// <returns>The refusal, or null.</returns>
    private CommandError? _CheckTarget(CommandDefinition definition, string? text, out TargetInstanceId? target)
    {
        target = null;
        string name = definition.Name;
        if (definition.TargetKind is not { } kind)
        {
            return text is null
                ? null
                : new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{name} takes no target."), "target");
        }

        if (text is null)
        {
            return new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{name} needs a target of kind {kind}."), "target");
        }

        if (!TargetInstanceId.TryParse(text, out TargetInstanceId id, out string? problem))
        {
            return new CommandError(CommandErrorCode.InvalidParameters, problem, "target");
        }

        if (!string.Equals(id.Kind, kind, StringComparison.Ordinal))
        {
            return new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Target {id} is of kind {id.Kind}; {name} needs kind {kind}."), "target");
        }

        if (!_Parts.Targets.Exists(id))
        {
            return new CommandError(CommandErrorCode.NotFound, Invariant($"Target {id} does not exist."), "target");
        }

        target = id;
        return null;
    }

    #endregion

    #region Dispatch and run

    /// <summary>A read runs at once on the caller's flow; a change or a destructive command waits on its serial
    /// queue.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>The answer.</returns>
    private async ValueTask<CommandResult<TResult>> _DispatchAsync<TParameters, TResult>(RegisteredCommand<TParameters,
        TResult> command,
        TParameters parameters, CommandContext context)
        where TParameters : class
        where TResult : class
    {
        CommandDefinition definition = command.Definition;
        CommandScope? caller = CommandScope.Current.Value;
        if (definition.Kind == CommandKind.Read)
        {
            return await RunHandlerAsync(command, parameters, context, null, caller).ConfigureAwait(false);
        }

        // Re-entrancy: a handler that submits to its own queue (also through a chain A → B → A) would wait for itself.
        string key = definition.OwnQueue ?? context.Target?.ToString() ?? AppQueue;
        if (caller is not null && caller.Holds(key, out CommandScope? running))
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.InvalidState,
                Invariant($"{definition.Name} cannot run while {running.Name} runs on the queue {key}: it would wait for itself.")));
        }

        QueuedRun<TParameters, TResult> item = new(this, command, parameters, context, key, caller);
        // A target key gets its target and the existence check, so a queue added while the target ends is withdrawn at
        // once.
        TargetInstanceId? queueTarget = definition.OwnQueue is null
            ? context.Target
            : null;
        EnqueueResult enqueued = _Queues.TryEnqueue(key, item, _Parts.QueuePerTarget, queueTarget, _TargetExists);
        if (enqueued == EnqueueResult.Full)
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.LimitExceeded, BaseAppLimits
                .HitMessage(_Parts.QueuePerTarget,
                Invariant($"The queue {key} holds {_Parts.QueuePerTarget.Definition.Format(_Parts.QueuePerTarget.Value)} waiting commands"))));
        }

        if (enqueued == EnqueueResult.Ended)
        {
            return CommandResult.Fail<TResult>(_Accepting
                ? new CommandError(CommandErrorCode.NotFound, Invariant($"Target {key} has ended."), "target")
                : _ShuttingDown);
        }

        // A caller that gives up while queued (an aborted request, a closed window) is answered at once and frees what
        // it holds.
        // The item stays queued: RunHandlerAsync sees the cancelled token and answers it without running the handler. A
        // command
        // that already runs gets the same token; a handler that ignores it may still finish after its caller was
        // answered.
        try
        {
            return await item.Answer.WaitAsync(context.Cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Cancelled, Invariant(
                $"{definition.Name} was cancelled before it ran.")));
        }
    }

    /// <summary>Runs a handler: on the queue consumer or inline for a read.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <param name="queueKey">The queue the command runs on, or null for a read.</param>
    /// <param name="caller">The scope of the caller at submit.</param>
    /// <returns>The answer; never throws.</returns>
    internal async Task<CommandResult<TResult>> RunHandlerAsync<TParameters, TResult>(RegisteredCommand<TParameters,
        TResult> command,
        TParameters parameters, CommandContext context, string? queueKey, CommandScope? caller)
        where TParameters : class
        where TResult : class
    {
        string name = command.Definition.Name;
        if (context.Cancellation.IsCancellationRequested)
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Cancelled, Invariant($"{name} was cancelled before it ran.")));
        }

        if (context.Target is { } target && !_Parts.Targets.Exists(target))
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.NotFound, Invariant($"Target {target} does not exist."), "target"));
        }

        // A command that waited while its plugin was marked failed is answered, not run.
        if (command.PluginName is { } plugin && _Parts.Containment.IsDisabled(plugin, out string? disabledText))
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Failed, disabledText));
        }

        // The scope is set inside this async method: it flows into the handler (and into a plugin's pool thread), not
        // back out.
        CommandScope.Current.Value = new CommandScope(queueKey, name, command.Definition.Kind, caller, context.Origin);

        // The journal state as the command starts decides its line: the command that turns the journal on is not
        // recorded, the one
        // that turns it off is (the journal shows what ran while it was on).
        bool journalOn = command.Definition.Kind != CommandKind.Read && _Parts.Journal.Enabled;
        try
        {
            CommandResult<TResult> result = await command.InvokeAsync(parameters, context, _Parts.Containment)
                .ConfigureAwait(false);
            if (!result.IsOk && result.Error.Message is null)
            {
                _Parts.Messages.Emit(MessageType.Error, command.Owner, Invariant($"{name} returned no answer."));
                return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Failed, Invariant($"{name} returned no answer.")));
            }

            if (result.IsOk)
            {
                await _JournalAsync(command, parameters, context, journalOn).ConfigureAwait(false);
                _NoteReset(command.Definition, context);
            }

            return result;
        }
        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Cancelled, Invariant($"{name} was cancelled.")));
        }
        catch (Exception exception)
        {
            // Security: the answer carries no exception text (threat: internal paths and data leak to agents; rejected:
            // the
            // exception message in the answer; residual risk: the owner's message text reaches the hub, which agents
            // read marked
            // untrusted). Catch everything: the handler is the top-level boundary of one command.
            _Parts.Messages.Emit(MessageType.Error, command.Owner, Invariant(
                $"{name} failed: {SafeExceptionText.Message(exception)}"), exception);
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Failed, Invariant($"{name} failed: see the Messages page")));
        }
    }

    /// <summary>Reports a command that ended ok as the reset of its target's kind
    /// (<see cref="TargetRegistry.TryGetReset"/>), so the
    /// values of the instance's settings scope that wait for a reset take effect
    /// (<see cref="TargetRegistry.ResetDone"/>).</summary>
    /// <param name="definition">The declaration of the command that ended ok.</param>
    /// <param name="context">The call: its target and whether it was a dry run.</param>
    /// <remarks>One place for every surface: the window, agents, the command line, and a replay all reach the handler
    /// here, so a
    /// reset activates the waiting values however it was started, and the reset command itself knows nothing of
    /// settings. A dry
    /// run reset nothing, so it activates nothing. Called on the instance's queue consumer before the next command of
    /// that queue
    /// runs; the event's handlers are contained (<see cref="TargetRegistry.RaiseReset"/>), so the answer stays ok.
    /// Cost: one
    /// frozen lookup per ok command with a target.</remarks>
    private void _NoteReset(CommandDefinition definition, CommandContext context)
    {
        if (context.DryRun || context.Target is not { } target || !_Parts.Targets.TryGetReset(target.Kind,
            out string? reset)
            || !string.Equals(reset, definition.Name, StringComparison.Ordinal))
        {
            return;
        }

        _Parts.Targets.RaiseReset(target);
    }

    /// <summary>Writes the journal line of a command that ended ok: a change or a destructive command, not a dry run,
    /// not
    /// <c>journal.replay</c> itself (its replayed lines are written instead), that started while
    /// <c>commands.journalEnabled</c>
    /// was on.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="command">The registered command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <param name="journalOn">Whether the journal was on as the command started.</param>
    /// <returns>A task that completes when the line is queued.</returns>
    /// <remarks>Written on the queue consumer before the next command of the queue starts, so the lines of one queue
    /// are in the
    /// order the commands ran. The parameters go through the masked options: a secret is written as <c>***</c>, never
    /// the value;
    /// they are never shortened, because a replay needs them whole.</remarks>
    private async ValueTask _JournalAsync<TParameters, TResult>(RegisteredCommand<TParameters, TResult> command,
        TParameters parameters,
        CommandContext context, bool journalOn)
        where TParameters : class
        where TResult : class
    {
        // A replay is recorded through its lines (they changed the state, and they keep origin replay in the file),
        // never as the
        // command journal.replay: such a line would later run inside another replay, which holds queue journal and
        // refuses it.
        CommandJournal journal = _Parts.Journal;
        bool replayCommand = ReferenceEquals(command.Definition, JournalCommands.Replay);
        if (command.Definition.Kind == CommandKind.Read || context.DryRun || replayCommand || !journalOn)
        {
            return;
        }

        // The command already ran: a parameter type that cannot be written back is reported, and the answer stays ok.
        byte[] parametersJson;
        try
        {
            parametersJson = JsonSerializer.SerializeToUtf8Bytes(parameters, command.Shape!
                .Masked); // Non-null: prepared at freeze.
        }
        catch (Exception exception) when (exception is JsonException
            or NotSupportedException
            or InvalidOperationException)
        {
            _Parts.Messages.Emit(MessageType.Error, "commands",
                Invariant($"The journal line of {command.Definition.Name} cannot be written: {SafeExceptionText.Message(exception)}"), exception);
            return;
        }

        await journal.WriteAsync(CommandJournal.FormatLine(_Parts.Time.GetUtcNow(), context.Origin, context.Target
            ?.ToString(), command.Definition.Name,
            context.Confirmed, parametersJson)).ConfigureAwait(false);
    }

    #endregion

    #region Submission and log

    /// <summary>Starts a submission: the sequence number and the time.</summary>
    /// <param name="name">The command name as given.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="target">The target text as given.</param>
    /// <returns>The submission.</returns>
    private CommandSubmission _Begin(string name, CommandOrigin origin, string? target) =>
        new(Interlocked.Increment(ref _Sequence), _Parts.Time.GetTimestamp(), _Parts.Time.GetUtcNow(), _Clip(name),
            origin, target);

    /// <summary>Refuses a typed call and logs it.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="submission">The submission.</param>
    /// <param name="error">The refusal.</param>
    /// <param name="parametersLog">The parameters text of the log entry.</param>
    /// <returns>The answer.</returns>
    private CommandResult<TResult> _Refuse<TResult>(CommandSubmission submission, CommandError error,
        ParameterLogText parametersLog)
        where TResult : class
    {
        _Finish(submission, false, error, parametersLog);
        return CommandResult.Fail<TResult>(error);
    }

    /// <summary>Refuses a JSON call and logs it.</summary>
    /// <param name="submission">The submission.</param>
    /// <param name="error">The refusal.</param>
    /// <param name="parametersLog">The parameters text of the log entry.</param>
    /// <returns>The answer.</returns>
    private JsonCommandAnswer _RefuseJson(CommandSubmission submission, CommandError error,
        ParameterLogText parametersLog)
    {
        _Finish(submission, false, error, parametersLog);
        return new JsonCommandAnswer(false, null, error, submission.Sequence);
    }

    /// <summary>Writes the one log entry of a submission.</summary>
    /// <param name="submission">The submission.</param>
    /// <param name="ok">Whether the command ended ok.</param>
    /// <param name="error">The error when not ok.</param>
    /// <param name="parametersLog">The parameters text with its size before any cut and its shortened mark.</param>
    private void _Finish(CommandSubmission submission, bool ok, CommandError error, ParameterLogText parametersLog)
    {
        CommandOutcome outcome = ok
            ? CommandOutcome.Ok
            : error.Code switch
            {
                CommandErrorCode.Cancelled => CommandOutcome.Cancelled,
                CommandErrorCode.Failed => CommandOutcome.Failed,
                _ => CommandOutcome.Refused,
            };
        CommandErrorCode? code = ok
            ? null
            : error.Code;
        Log.Append(new CommandLogEntry(submission.Sequence, submission.Time, submission.Origin, submission.Target,
            submission.Name, outcome, code,
            _Parts.Time.GetElapsedTime(submission.Timestamp), parametersLog.Json, parametersLog.Shortened, parametersLog
                .Bytes));
    }

    /// <summary>The flag of one origin.</summary>
    /// <param name="origin">The origin.</param>
    /// <returns>The flag.</returns>
    internal static CommandOrigins FlagOf(CommandOrigin origin) => (CommandOrigins)(1 << (int)origin);

    /// <summary>Clips a command name for an answer or the log.</summary>
    /// <param name="name">The name.</param>
    /// <returns>At most 128 characters.</returns>
    private static string _Clip(string name) => name.Length <= _MaxNameEcho
        ? name
        : name[.._MaxNameEcho];

    #endregion

    #region Queued run

    /// <summary>A typed command waiting on a queue; its answer completes asynchronously, so the caller's continuation
    /// never runs
    /// on the consumer.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="command">The registered command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <param name="key">The queue key.</param>
    /// <param name="caller">The scope of the caller at submit.</param>
    private sealed class QueuedRun<TParameters, TResult>(CommandPipeline pipeline, RegisteredCommand<TParameters,
        TResult> command,
        TParameters parameters, CommandContext context, string key, CommandScope? caller) : QueuedCommand
        where TParameters : class
        where TResult : class
    {
        /// <summary>The answer.</summary>
        private readonly TaskCompletionSource<CommandResult<TResult>> _Answer = new(TaskCreationOptions
            .RunContinuationsAsynchronously);

        /// <summary>The answer the caller awaits.</summary>
        internal Task<CommandResult<TResult>> Answer => _Answer.Task;

        /// <inheritdoc/>
        internal override async Task RunAsync() =>
            _Answer.TrySetResult(await pipeline.RunHandlerAsync(command, parameters, context, key, caller)
                .ConfigureAwait(false));

        /// <inheritdoc/>
        internal override void Reject(CommandError error) => _Answer.TrySetResult(CommandResult.Fail<TResult>(error));
    }

    #endregion
}
