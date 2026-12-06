// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>
/// The commands and target kinds of an application: filled before the start, frozen by it (every declaration checked),
/// and
/// extended later only by plugins as a whole (all or nothing). Thread-safe: reads are lock-free snapshots; writes take
/// one lock.
/// </summary>
/// <seealso cref="CommandPipeline"/>
/// <seealso cref="CommandCatalog"/>
public sealed class CommandRegistry
{
    #region State

    /// <summary>Longest owner text.</summary>
    private const int _MaxOwnerLength = 200;

    /// <summary>Guards the write state.</summary>
    private readonly Lock _Lock = new();

    // Thread safety: one lock serializes the writers (Add, AddTargetKind, TryFreeze, TryAddLate), which run at start
    // and when a
    // plugin adds its commands. The checks, schema building, and publish of a freeze stay inside the lock on purpose:
    // the
    // duplicate check and the publish must be one step, and no reader waits on it, because every command lookup reads
    // the
    // published frozen snapshot with a volatile read. Rejected: a compare-exchange loop, which would rebuild every
    // schema on
    // each retry.

    /// <summary>The commands in registration order until freeze.</summary>
    private readonly List<RegisteredCommand> _Pending = [];

    /// <summary>The target kinds with their owners, UI names, and the names of their reset commands (null for a kind
    /// without one).</summary>
    private readonly Dictionary<string, (string Owner, LocalText UiName, string? Reset)> _Kinds = new(StringComparer
        .Ordinal);

    /// <summary>The published commands by name.</summary>
    private FrozenDictionary<string, RegisteredCommand> _Published = FrozenDictionary<string, RegisteredCommand>.Empty;

    /// <summary>The published catalog.</summary>
    private CommandCatalog _Catalog = new([]);

    /// <summary>Whether the registry was frozen.</summary>
    private bool _Frozen;

    /// <summary>Creates an empty registry; <see cref="CoreBuilder.Commands"/> holds the one of an
    /// application.</summary>
    internal CommandRegistry()
    {
    }

    /// <summary>Raised after plugins added commands, outside the lock.</summary>
    internal event Action? CatalogChanged;

    /// <summary>The published catalog.</summary>
    internal CommandCatalog Catalog => Volatile.Read(ref _Catalog);

    /// <summary>The registered target kinds.</summary>
    internal IReadOnlyCollection<string> TargetKinds
    {
        get
        {
            lock (_Lock)
            {
                return [.. _Kinds.Keys];
            }
        }
    }

    /// <summary>The registered target kinds with their UI names: a copy.</summary>
    internal IReadOnlyDictionary<string, LocalText> TargetKindNames
    {
        get
        {
            lock (_Lock)
            {
                return _Kinds.ToDictionary(static pair => pair.Key, static pair => pair.Value.UiName, StringComparer
                    .Ordinal);
            }
        }
    }

    /// <summary>The registered target kinds with their owners and UI names, in no particular order: a copy. The action
    /// registry makes
    /// each one a subject kind with the same owner.</summary>
    internal IReadOnlyList<(string Kind, string Owner, LocalText UiName)> TargetKindEntries
    {
        get
        {
            lock (_Lock)
            {
                return [.. _Kinds.Select(static pair => (pair.Key, pair.Value.Owner, pair.Value.UiName))];
            }
        }
    }

    /// <summary>The target kinds that declare a reset, with the name of their reset command: a copy. The target
    /// registry answers
    /// <see cref="TargetRegistry.TryGetReset"/> from it.</summary>
    /// <remarks>Read after <see cref="TryFreeze"/>: only then is each name checked to be a command targeted at its
    /// kind.</remarks>
    internal IReadOnlyDictionary<string, string> TargetKindResets
    {
        get
        {
            lock (_Lock)
            {
                Dictionary<string, string> resets = new(StringComparer.Ordinal);
                foreach (KeyValuePair<string, (string Owner, LocalText UiName, string? Reset)> pair in _Kinds)
                {
                    if (pair.Value.Reset is { } reset)
                    {
                        resets[pair.Key] = reset;
                    }
                }

                return resets;
            }
        }
    }

    #endregion

    #region Registration

    /// <summary>Adds a command of the base or the application.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="definition">The declaration.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="owner">Who adds it, 1 to 200 characters (shown in the catalog and named in Errors).</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The owner breaks its rule or the name is registered already (naming both
    /// owners).</exception>
    /// <exception cref="InvalidOperationException">The registry is frozen.</exception>
    public void Add<TParameters, TResult>(CommandDefinition<TParameters, TResult> definition,
        CommandHandler<TParameters, TResult> handler,
        string owner)
        where TParameters : class
        where TResult : class => Add(new RegisteredCommand<TParameters, TResult>(definition, handler, owner, null));

    /// <summary>Adds a registered command (the base, the application, or a test with a plugin-owned command).</summary>
    /// <param name="command">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    /// <exception cref="ArgumentException">The name is registered already.</exception>
    /// <exception cref="InvalidOperationException">The registry is frozen.</exception>
    internal void Add(RegisteredCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_Lock)
        {
            if (_Frozen)
            {
                throw new InvalidOperationException(Invariant($"{command.Definition.Name}: commands are added before the start; plugins add theirs as a whole."));
            }

            RegisteredCommand? existing = _Pending.Find(other => string.Equals(other.Definition.Name, command.Definition
                .Name, StringComparison.Ordinal));
            if (existing is not null)
            {
                throw new ArgumentException(Invariant($"The command {command.Definition.Name} of {command.Owner} is registered already by {existing.Owner}."),
                    nameof(command));
            }

            _Pending.Add(command);
        }
    }

    /// <summary>Adds a target kind with the name a person reads for it and, optionally, the command that resets one
    /// instance.</summary>
    /// <param name="kind">The kind: <c>[a-z][a-z0-9]*</c>, at most 64 characters.</param>
    /// <param name="uiName">The UI name of the kind in the window language, for example <c>Counter</c>;
    /// <c>instances.list</c> answers
    /// it in English as <c>kindName</c>.</param>
    /// <param name="owner">Who adds it.</param>
    /// <param name="resetCommand">The name of a command targeted at <paramref name="kind"/> that resets one instance,
    /// or
    /// <see langword="null"/> for a kind without a reset. After that command answers ok for an instance, the base
    /// activates the
    /// values of the instance's settings scope that wait for a reset (<see cref="SettingsService.ActivateReset"/>); the
    /// command
    /// itself knows nothing of settings. The start checks that the command exists and is targeted at the kind.</param>
    /// <exception cref="ArgumentNullException"><paramref name="kind"/> or <paramref name="uiName"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException">The kind breaks its rule or exists already, the owner breaks its rule, or
    /// <paramref name="resetCommand"/> is not a command name.</exception>
    /// <exception cref="InvalidOperationException">The registry is frozen.</exception>
    /// <remarks>A reset command that does not exist or is targeted at another kind refuses the start (exit 1) with
    /// <c>The reset command {command} of the kind {kind} does not exist or is not targeted at {kind}.</c>: a
    /// programming error of the
    /// declarer, found before any window opens.</remarks>
    /// <seealso cref="TargetRegistry.TryGetReset"/>
    /// <example>
    /// <code>
    /// builder.Commands.AddTargetKind("counter", LocalText.Of&lt;SampleTexts&gt;(static t =&gt; t.CounterKind),
    /// "Sample");
    /// builder.Commands.AddTargetKind("box", LocalText.Fixed("Box"), "Sample", resetCommand: "sample.box.reset");
    /// </code>
    /// </example>
    public void AddTargetKind(string kind, LocalText uiName, string owner, string? resetCommand = null)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(uiName);
        CheckOwner(owner);
        if (!CommandDefinition.IsValidKind(kind))
        {
            throw new ArgumentException(Invariant($"The target kind '{kind}' is not a lower-case letter followed by lower-case letters and digits, at most {CommandDefinition.MaxKindLength} characters."), nameof(kind));
        }

        // The name rule here, the existence and the target kind at the freeze: the command may be added after its kind.
        if (resetCommand is not null && !CommandDefinition.IsValidName(resetCommand))
        {
            throw new ArgumentException(Invariant($"The reset command '{StrictParameters.Clip(resetCommand)}' of the kind {kind} is not a command name."), nameof(
                resetCommand));
        }

        lock (_Lock)
        {
            if (_Frozen)
            {
                throw new InvalidOperationException(Invariant($"The target kind {kind} is added after the start."));
            }

            if (!_Kinds.TryAdd(kind, (owner, uiName, resetCommand)))
            {
                throw new ArgumentException(Invariant($"The target kind {kind} of {owner} is registered already by {_Kinds[kind].Owner}."), nameof(kind));
            }
        }
    }

    /// <summary>Checks an owner text.</summary>
    /// <param name="owner">The owner.</param>
    /// <exception cref="ArgumentException">The owner is empty or longer than 200 characters.</exception>
    internal static void CheckOwner(string owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (owner.Trim().Length == 0 || owner.Length > _MaxOwnerLength)
        {
            throw new ArgumentException(Invariant($"An owner is 1 to {_MaxOwnerLength} characters."), nameof(owner));
        }
    }

    #endregion

    #region Freeze and lookup

    /// <summary>Checks every command in registration order, then the reset command of every target kind, and publishes
    /// the
    /// snapshot and the catalog.</summary>
    /// <param name="problem">The first problem: a destructive command without dry run, an unknown target kind, a broken
    /// example,
    /// a secret on a non-text member, a schema that cannot be exported, or a reset command that does not exist or is
    /// not targeted
    /// at its kind.</param>
    /// <returns><see langword="true"/> when every command and every reset passed.</returns>
    internal bool TryFreeze([NotNullWhen(false)] out string? problem)
    {
        lock (_Lock)
        {
            foreach (RegisteredCommand command in _Pending)
            {
                if (!_TryCheck(command, out problem))
                {
                    return false;
                }
            }

            if (!_TryCheckResets(out problem))
            {
                return false;
            }

            _Frozen = true;
            _Publish(_Pending);
        }

        problem = null;
        return true;
    }

    /// <summary>Adds the commands of one plugin after the start: the same checks, all or nothing.</summary>
    /// <param name="commands">The commands.</param>
    /// <param name="problem">The first problem.</param>
    /// <returns><see langword="true"/> when every command was added.</returns>
    internal bool TryAddLate(IReadOnlyList<RegisteredCommand> commands, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(commands);
        lock (_Lock)
        {
            HashSet<string> names = new(_Published.Keys, StringComparer.Ordinal);
            foreach (RegisteredCommand command in commands)
            {
                if (!names.Add(command.Definition.Name))
                {
                    problem = Invariant($"The command {command.Definition.Name} of {command.Owner} is registered already.");
                    return false;
                }

                if (!_TryCheck(command, out problem))
                {
                    return false;
                }
            }

            _Publish([.. _Published.Values, .. commands]);
        }

        CatalogChanged?.Invoke();
        problem = null;
        return true;
    }

    /// <summary>The checks of one command.</summary>
    /// <param name="command">The command.</param>
    /// <param name="problem">The problem.</param>
    /// <returns><see langword="true"/> when the command passed.</returns>
    private bool _TryCheck(RegisteredCommand command, [NotNullWhen(false)] out string? problem)
    {
        CommandDefinition definition = command.Definition;
        if (definition.Kind == CommandKind.Destructive && !definition.SupportsDryRun)
        {
            problem = Invariant($"The destructive command {definition.Name} offers no dry run; declare supportsDryRun and handle CommandContext.DryRun.");
            return false;
        }

        if (definition.TargetKind is { } kind && !_Kinds.ContainsKey(kind))
        {
            problem = Invariant($"The command {definition.Name} names the target kind {kind}, which no one registered.");
            return false;
        }

        return command.TryPrepare(out problem);
    }

    /// <summary>Checks that the reset command of every target kind is a command of the start targeted at that kind;
    /// call under
    /// <see cref="_Lock"/>.</summary>
    /// <param name="problem">
    /// <c>The reset command {command} of the kind {kind} does not exist or is not targeted at {kind}.</c>
    /// for the
    /// first kind (in no particular order) whose reset fails.</param>
    /// <returns><see langword="true"/> when every declared reset passed (also when no kind declares one).</returns>
    /// <remarks>Only the commands of the start count: plugins add their commands later and declare no target kinds, so
    /// a reset
    /// never depends on a plugin that may be missing. Cost: one scan of the commands per kind with a reset; runs once
    /// per start.</remarks>
    private bool _TryCheckResets([NotNullWhen(false)] out string? problem)
    {
        foreach (KeyValuePair<string, (string Owner, LocalText UiName, string? Reset)> pair in _Kinds)
        {
            if (pair.Value.Reset is not { } reset)
            {
                continue;
            }

            string kind = pair.Key;
            RegisteredCommand? command = _Pending.Find(candidate => string.Equals(candidate.Definition.Name, reset,
                StringComparison.Ordinal));
            if (command is null || !string.Equals(command.Definition.TargetKind, kind, StringComparison.Ordinal))
            {
                problem = Invariant($"The reset command {reset} of the kind {kind} does not exist or is not targeted at {kind}.");
                return false;
            }
        }

        problem = null;
        return true;
    }

    /// <summary>Publishes the snapshot and the catalog of <paramref name="commands"/>.</summary>
    /// <param name="commands">Every command.</param>
    private void _Publish(IEnumerable<RegisteredCommand> commands)
    {
        FrozenDictionary<string, RegisteredCommand> published = commands.ToFrozenDictionary(static command => command
            .Definition.Name, StringComparer.Ordinal);
        Volatile.Write(ref _Published, published);
        Volatile.Write(ref _Catalog, new CommandCatalog(published.Values.Select(static command => command
            .Descriptor!))); // Non-null: prepared.
    }

    /// <summary>Finds a command by name in the published snapshot.</summary>
    /// <param name="name">The name.</param>
    /// <param name="command">The command when found.</param>
    /// <returns><see langword="true"/> when it exists.</returns>
    internal bool TryGet(string name, [NotNullWhen(true)] out RegisteredCommand? command) => Volatile.Read(
        ref _Published).TryGetValue(name, out command);

    /// <summary>Finds a command by its definition object; a foreign definition of the same name is unknown.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="command">The command when found.</param>
    /// <returns><see langword="true"/> when the definition is the registered one.</returns>
    internal bool TryGet(CommandDefinition definition, [NotNullWhen(true)] out RegisteredCommand? command)
    {
        if (TryGet(definition.Name, out command) && ReferenceEquals(command.Definition, definition))
        {
            return true;
        }

        command = null;
        return false;
    }

    #endregion
}

/// <summary>One registered command: declaration, handler, owner, and what the start prepared (shape, schema,
/// descriptor).</summary>
internal abstract class RegisteredCommand
{
    /// <summary>Stores the registration.</summary>
    /// <param name="definition">The declaration.</param>
    /// <param name="owner">Who registered it.</param>
    /// <param name="pluginName">The unique name of the plugin that supplied the handler, or
    /// <see langword="null"/>.</param>
    private protected RegisteredCommand(CommandDefinition definition, string owner, string? pluginName)
    {
        ArgumentNullException.ThrowIfNull(definition);
        CommandRegistry.CheckOwner(owner);
        Definition = definition;
        Owner = owner;
        PluginName = pluginName;
    }

    /// <summary>The declaration.</summary>
    internal CommandDefinition Definition { get; }

    /// <summary>Who registered it (a display name; may repeat).</summary>
    internal string Owner { get; }

    /// <summary>The unique name of the plugin that supplied the handler; <see langword="null"/> for base and
    /// application commands.
    /// The pipeline decides "plugin-owned" by this member alone, never by the owner text.</summary>
    internal string? PluginName { get; }

    /// <summary>The descriptor; set by <see cref="TryPrepare"/>.</summary>
    internal CommandDescriptor? Descriptor { get; private protected set; }

    /// <summary>The secret members of the parameters.</summary>
    internal abstract FrozenSet<string> SecretNames { get; }

    /// <summary>Builds the shape and the schemas and reads every example strictly.</summary>
    /// <param name="problem">The first problem.</param>
    /// <returns><see langword="true"/> when the command is ready.</returns>
    internal abstract bool TryPrepare([NotNullWhen(false)] out string? problem);

    /// <summary>Runs the command from JSON through the typed part of the pipeline.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="utf8">The UTF-8 parameters.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="options">The call options.</param>
    /// <param name="submission">The submission.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The JSON answer.</returns>
    internal abstract ValueTask<JsonCommandAnswer> RunJsonAsync(CommandPipeline pipeline, ReadOnlyMemory<byte> utf8,
        CommandOrigin origin,
        CommandCallOptions options, CommandSubmission submission, CancellationToken cancellationToken);

    /// <summary>A plugin-owned command; only the plugin composition creates it.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="definition">The declaration.</param>
    /// <param name="handler">The plugin's handler.</param>
    /// <param name="owner">The plugin's display name.</param>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <returns>The command.</returns>
    internal static RegisteredCommand<TParameters, TResult> ForPlugin<TParameters, TResult>(
        CommandDefinition<TParameters, TResult> definition,
        CommandHandler<TParameters, TResult> handler, string owner, string pluginName)
        where TParameters : class
        where TResult : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginName);
        return new RegisteredCommand<TParameters, TResult>(definition, handler, owner, pluginName);
    }
}

/// <summary>One registered typed command.</summary>
/// <typeparam name="TParameters">The parameters record.</typeparam>
/// <typeparam name="TResult">The result record.</typeparam>
internal sealed class RegisteredCommand<TParameters, TResult> : RegisteredCommand
    where TParameters : class
    where TResult : class
{
    /// <summary>The handler.</summary>
    private readonly CommandHandler<TParameters, TResult> _Handler;

    /// <summary>Stores the registration.</summary>
    /// <param name="definition">The declaration.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="owner">Who registered it.</param>
    /// <param name="pluginName">The plugin's unique name, or <see langword="null"/>.</param>
    internal RegisteredCommand(CommandDefinition<TParameters, TResult> definition, CommandHandler<TParameters,
        TResult> handler, string owner,
        string? pluginName)
        : base(definition, owner, pluginName)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Typed = definition;
        _Handler = handler;
    }

    /// <summary>The typed declaration.</summary>
    internal CommandDefinition<TParameters, TResult> Typed { get; }

    /// <summary>The strict reader's shape; set by <see cref="TryPrepare"/>.</summary>
    internal ParameterShape<TParameters>? Shape { get; private set; }

    /// <summary>The type info of the result.</summary>
    internal JsonTypeInfo<TResult> ResultInfo { get; } = (JsonTypeInfo<TResult>)BaseJson.Options.GetTypeInfo(
        typeof(TResult));

    /// <inheritdoc/>
    internal override FrozenSet<string> SecretNames => Shape is null
        ? FrozenSet<string>.Empty
        : Shape.SecretNames;

    /// <inheritdoc/>
    internal override bool TryPrepare([NotNullWhen(false)] out string? problem)
    {
        if (Shape is not null)
        {
            problem = null;
            return true;
        }

        ParameterShape<TParameters> shape = new();

        // A secret is masked as text; a secret number or object would be written as a string of another type.
        foreach (JsonPropertyInfo property in shape.TypeInfo.Properties)
        {
            if (BaseJson.IsSecret(property) && property.PropertyType != typeof(string))
            {
                problem = Invariant($"{typeof(TParameters).Name}.{property.Name}: a secret parameter must be text.");
                return false;
            }
        }

        foreach (CommandExample example in Definition.Examples)
        {
            if (!StrictParameters.TryRead(Encoding.UTF8.GetBytes(example.ParametersJson), shape, Definition.Name, out _,
                out CommandError error))
            {
                problem = Invariant($"The example '{example.Title}' of {Definition.Name}: {error.Message}");
                return false;
            }
        }

        string parametersSchema;
        string resultSchema;
        try
        {
            parametersSchema = CommandCatalog.SchemaOf(typeof(TParameters), closed: true);
            resultSchema = CommandCatalog.SchemaOf(typeof(TResult), closed: false);
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or NotSupportedException
            or ArgumentException)
        {
            problem = Invariant($"The parameters of {Definition.Name} have no JSON schema: {exception.Message}");
            return false;
        }

        Shape = shape;
        Descriptor = new CommandDescriptor(Definition.Name, Definition.Description, Definition.Kind, Definition
            .TargetKind,
            Definition.ReachableBeforeAcceptance, parametersSchema, resultSchema, Definition.Examples, Owner,
                PluginName is not null,
            Definition.SupportsDryRun);
        problem = null;
        return true;
    }

    /// <inheritdoc/>
    internal override ValueTask<JsonCommandAnswer> RunJsonAsync(CommandPipeline pipeline, ReadOnlyMemory<byte> utf8,
        CommandOrigin origin,
        CommandCallOptions options, CommandSubmission submission, CancellationToken cancellationToken) =>
        pipeline.RunJsonTypedAsync(this, utf8, origin, options, submission, cancellationToken);

    /// <summary>Runs the handler: base and application handlers on the caller's flow; a plugin's handler bounded on a
    /// pool thread.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <param name="containment">The plugin seam.</param>
    /// <returns>The answer. A plugin's call that did not succeed answers <see cref="CommandErrorCode.Cancelled"/> when
    /// the caller's
    /// token was cancelled and the bound did not end it (the plugin is not charged with a fault), else the
    /// containment's
    /// <see cref="CommandErrorCode.Failed"/> answer.</returns>
    internal async ValueTask<CommandResult<TResult>> InvokeAsync(TParameters parameters, CommandContext context,
        PluginContainment containment)
    {
        if (PluginName is not { } plugin)
        {
            return await _Handler(parameters, context).ConfigureAwait(false);
        }

        // Security: the plugin is not trusted to return. The bound is the live plugins.callTimeout; at the bound the
        // consumer goes
        // on with the next command of its queue (the abandoned call keeps its pool thread and is counted by
        // PluginCalls).
        // Rejected: awaiting the handler directly (one hung plugin would stop the queue "app" for every other plugin
        // and the base).
        if (containment.IsDisabled(plugin, out string? disabledText))
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Failed, disabledText, null));
        }

        CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(context.Cancellation);
        CommandContext bound = context with { Cancellation = abandon.Token };
        PluginCallResult<CommandResult<TResult>> call = await containment.RunTaskAsync(plugin, Definition.Name,
            () => _RunPluginHandlerAsync(parameters, bound, context.Cancellation), context.Cancellation).ConfigureAwait(
                false);
        if (call.Succeeded)
        {
            abandon.Dispose();
            return call.Value;
        }

        // A handler that watches its token ends; one that ignores it stays abandoned. The source is not disposed here:
        // the
        // abandoned handler may still register on its token, and a disposed source would make that throw inside plugin
        // code.
        await abandon.CancelAsync().ConfigureAwait(false);

        // The caller cancelled (its token, not the bound): the call was cancelled, not failed, and it is no fault of
        // the plugin.
        if (context.Cancellation.IsCancellationRequested && !call.TimedOut)
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Cancelled,
                Invariant($"{Definition.Name} was cancelled."), null));
        }

        return containment.ToAnswer<TResult>(Definition.Name, plugin, call);
    }

    /// <summary>Runs a plugin's handler and turns the cancellation its caller asked for into a cancelled
    /// answer.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="bound">The call with the token the handler watches (the caller's, linked to the abandon
    /// source).</param>
    /// <param name="caller">The caller's own token.</param>
    /// <returns>The handler's answer, or <see cref="CommandErrorCode.Cancelled"/> when the handler ended with
    /// <see cref="OperationCanceledException"/> after the caller cancelled.</returns>
    /// <remarks>Why here: a handler that honours a cancel ends by throwing, and the plugin guard below the containment
    /// reports every
    /// throw as a failed plugin call with one Error message. A cancel the caller asked for is no failure, so it never
    /// reaches the
    /// guard as one. Any other exception, and a cancellation the caller did not ask for, still does.</remarks>
    private async Task<CommandResult<TResult>> _RunPluginHandlerAsync(TParameters parameters, CommandContext bound,
        CancellationToken caller)
    {
        try
        {
            return await _Handler(parameters, bound).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (caller.IsCancellationRequested)
        {
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.Cancelled,
                Invariant($"{Definition.Name} was cancelled."), null));
        }
    }
}
