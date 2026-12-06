// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Plugin;

/// <summary>The sample plugin: a setting and a limit of its own, a greeting through a private library, files in its
/// data folder, a
/// job, and a call of the sample's command, all through its builder and its context only.</summary>
/// <remarks>
/// Not thread-safe during configure (the loader calls it on one thread); the start runs once.
/// Sync: docs/plugins/guide.md
/// § 14.2 (the entry attribute and the command registration).</remarks>
[PluginEntry("sample.plugin", "Sample plugin", "Shows what a plugin of the sample can do.")]
public sealed class SamplePlugin : ISamplePlugin
{
    /// <summary>The key of the plugin's setting.</summary>
    private const string _GreetingKey = "sampleplugin.greeting";

    /// <summary>The message sink of the plugin.</summary>
    private IMessageSink? _Messages;

    /// <summary>The jobs of the application.</summary>
    private JobManager? _Jobs;

    /// <summary>The command runner of the plugin.</summary>
    private ICommandRunner? _Commands;

    /// <summary>The plugin's display name.</summary>
    private string _UiName = string.Empty;

    /// <summary>The live holder of <see cref="SamplePluginLimits.EmitTextSize"/>, or null until the start read it from
    /// the
    /// application settings.</summary>
    /// <remarks>Thread safety: written once by <see cref="StartAsync"/> with <see cref="Volatile.Write{T}(ref T, T)"/>
    /// and read by the
    /// command handler on any thread with <see cref="Volatile.Read{T}(ref readonly T)"/>; the holder itself is
    /// thread-safe.</remarks>
    private Limit? _EmitTextSize;

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Options = new();

    /// <summary><c>sampleplugin.emit</c>: emits a text as an Info message of this plugin.</summary>
    /// <remarks>An empty text is refused here (a message needs words); the longest text is the limit
    /// <see cref="SamplePluginLimits.EmitTextSize"/>, which the handler checks through its live holder.</remarks>
    public static CommandDefinition<SampleEmitParameters, Done> Emit { get; } = new("sampleplugin.emit",
        "Emits the given text as an Info message of the sample plugin; the text has 1 character or more, and at most the limit "
        + "sampleplugin.emitTextSize.", CommandKind.Change,
        validate: static parameters => parameters.Text.Length < 1
            ? new CommandError(CommandErrorCode.InvalidParameters, "text must not be empty.", "text")
            : null);

    /// <summary><c>sampleplugin.fail</c>: emits the Error <c>Sample failed</c> with an exception and one Info
    /// <c>Sample plugin recovered</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Fail { get; } = new("sampleplugin.fail",
        "Emits the Error Sample failed with an exception and one Info Sample plugin recovered.", CommandKind.Change);

    /// <summary><c>sampleplugin.hello</c>: emits one Info message <c>Hello from the sample plugin</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Hello { get; } = new("sampleplugin.hello",
        "Emits one Info message: Hello from the sample plugin.", CommandKind.Change);

    /// <summary><c>sampleplugin.greet</c>: emits one Info message that greets a counter and answers the greeting; the
    /// plugin's action
    /// <c>sample.plugin.greet</c> runs it.</summary>
    public static CommandDefinition<SampleGreetParameters, SampleGreeting> Greet { get; } = new("sampleplugin.greet",
        "Greets the target counter: emits the Info message Hello, counter {counter} of the sample plugin and answers the same text; counter "
        + "names the target's instance (run it with the target counter:{counter}).", CommandKind.Change, targetKind: "counter",
        validate: static parameters => TargetInstanceId.TryParse("counter:" + parameters.Counter, out _, out _)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters,
                "counter is not an instance text: 1 to 128 letters, digits, dots, dashes, or underscores.", "counter"),
        examples: [new CommandExample("Greet counter 1", "{\"counter\":\"1\"}")]);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        _Messages = builder.Messages;
        _Jobs = builder.Jobs;
        _Commands = builder.Commands;
        _UiName = builder.Plugin.UiName;
        builder.AddCommand(Hello, (_, _) =>
        {
            _Messages?.Emit(MessageType.Info, string.Empty, "Hello from the sample plugin");
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });

        // Its page, its part of Welcome, and an app menu entry in its own branch (the shell shows the plugin mark on
        // both). The page
        // names plug, a Lucide icon of the bundled set that no base page uses: a plugin names any icon of the set
        // without adding one.
        builder.AddPage<PluginPage>(new PageDeclaration("sample-plugin", LocalText.Fixed("Plugin page"), "plug", MenuPlace.Application, 300,
            ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
        builder.AddWelcomeContent<PluginWelcome>();
        builder.AddMenuEntry(new AppMenuEntry("Say hello", LocalText.Fixed("Say hello"), Hello.Name, null, builder.Plugin.Name));

        // The same greeting three submenu levels inside the plugin's branch: a plugin nests like the application.
        builder.AddMenuEntry(new AppMenuEntry("Plugin demo/Plugin level 2/Plugin level 3/Plugin deep entry", LocalText.Fixed("Plugin deep entry"),
            Hello.Name, null, builder.Plugin.Name));
        builder.AddCommand(Fail, (_, _) =>
        {
            _Messages?.Emit(MessageType.Error, string.Empty, "Sample failed", new InvalidOperationException("sample failure"));
            _Messages?.Emit(MessageType.Info, string.Empty, "Sample plugin recovered");
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
        builder.AddCommand(Emit, (parameters, _) => ValueTask.FromResult(_EmitText(parameters.Text)));
        builder.AddSettings(SettingScopeId.Application, static registrar =>
        {
            registrar.RegisterGroup("sampleplugin", "Sample plugin", "The settings of the sample plugin.");
            _ = registrar.RegisterStringSetting(_GreetingKey, "Plugin greeting", "sampleplugin",
                "Hello from the plugin", "The greeting of the sample plugin.",
                placeholder: "e.g. Hello from the plugin");

            // The plugin's limits are application settings like the base's: the Settings page shows them in the Limits
            // group.
            foreach (LimitDefinition definition in SamplePluginLimits.All)
            {
                _ = registrar.RegisterLimit(definition);
            }
        });

        // An action for the application's subject kind counter: the base lists it after the application's own actions,
        // in the plugin's
        // own submenu, and runs the greeting for the counter of the subject.
        builder.AddCommand(Greet, (parameters, context) =>
        {
            // The parameters must name the call's target, so a greeting never names another counter than the one it
            // runs on.
            if (context.Target is not { } target || !string.Equals(target.Instance, parameters.Counter, StringComparison
                .Ordinal))
            {
                return ValueTask.FromResult(CommandResult.Fail<SampleGreeting>(new CommandError(CommandErrorCode
                    .InvalidParameters,
                    "counter must name the instance of the target counter.", "counter")));
            }

            string text = Invariant($"Hello, counter {parameters.Counter}");
            _Messages?.Emit(MessageType.Info, string.Empty, text);
            return ValueTask.FromResult(CommandResult.Ok(new SampleGreeting(text)));
        });
        builder.AddAction(new ActionDefinition("sample.plugin.greet", LocalText.Fixed("Say hello to this counter"), Icons.Messages,
            LocalText.Fixed("Greets this counter in Messages"), "counter", Greet.Name, GreetParameters));

        // Closing work: runs when the application ends, after the application's own and before the jobs and the UI
        // state are gone.
        builder.AddClosingWork("sampleplugin.closing", _CloseAsync);
    }

    /// <summary>The plugin's closing work: reads the theme of the UI state with <c>ui.state</c> and writes the Info
    /// message
    /// <c>Sample plugin closed cleanly (theme dark).</c>, which the base writes to the log file.</summary>
    /// <param name="cancellationToken">Cancelled at the limit <c>app.closingWait</c>; the command call observes
    /// it.</param>
    /// <returns>A task that completes after the message.</returns>
    /// <remarks>Commands still run while closing work runs; a refused read names the reason instead of the
    /// theme.</remarks>
    private async Task _CloseAsync(CancellationToken cancellationToken)
    {
        if (_Commands is not { } commands || _Messages is not { } messages)
        {
            return;
        }

        CommandResult<UiStateResult> state = await commands.RunAsync(UiCommands.State, new(), CommandOrigin.Plugin,
            _Options,
            cancellationToken).ConfigureAwait(false);
        string theme = state.IsOk && state.Value is { } value
            ? Invariant($"theme {value.Theme}")
            : Invariant($"the theme was not read: {state.Error.Message}");
        messages.Emit(MessageType.Info, string.Empty, Invariant($"Sample plugin closed cleanly ({theme})."));
    }

    /// <summary>Emits the text of <c>sampleplugin.emit</c> as an Info message when it is within
    /// <see cref="SamplePluginLimits.EmitTextSize"/>.</summary>
    /// <param name="text">The text, 1 character or more (the command's validation refused an empty one).</param>
    /// <returns>Ok; <c>LimitExceeded</c> with the hit sentence when the text is longer than the limit in effect;
    /// <c>InvalidState</c>
    /// before the plugin started (the limit's live holder comes with the start).</returns>
    private CommandResult<Done> _EmitText(string text)
    {
        // Security: the text comes from agents. The limit is read once per call from its live holder, so a changed
        // setting applies to
        // the next call; a longer text is refused whole, never cut. Rejected: a fixed bound in the validation (the user
        // could not
        // change it). Residual risk: none beyond the message and command size limits of the base.
        if (Volatile.Read(ref _EmitTextSize) is not { } limit)
        {
            return CommandResult.Fail<Done>(new CommandError(CommandErrorCode.InvalidState,
                "The sample plugin has not started yet; run sampleplugin.emit again when it has started."));
        }

        LimitValue effective = limit.Value;
        if (text.Length > effective.Ceiling)
        {
            return CommandResult.Fail<Done>(new CommandError(CommandErrorCode.LimitExceeded,
                BaseAppLimits.HitMessage(limit.Definition, Invariant($"The text has {text.Length} characters"), effective), "text"));
        }

        _Messages?.Emit(MessageType.Info, string.Empty, text);
        return CommandResult.Ok<Done>(new());
    }

    /// <summary>The parameters of <c>sampleplugin.greet</c> for a counter subject.</summary>
    /// <param name="subject">The counter, for example <c>counter:1</c>.</param>
    /// <returns>The JSON text, for example <c>{"counter":"1"}</c>.</returns>
    /// <remarks>Security: written by the JSON serializer, so a value with a quote stays one string; the command still
    /// checks it.</remarks>
    internal static string GreetParameters(Subject subject) => JsonSerializer.Serialize(new SampleGreetParameters(
        subject.Value), BaseJson.Options);

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The live holder of the emit limit, first: the command may run as soon as the start published it. Non-null:
        // the plugin
        // registered the limit in the application settings at its commit.
        Volatile.Write(ref _EmitTextSize, context.ApplicationSettings.GetLiveLimit(SamplePluginLimits.EmitTextSize
            .Key)!);

        // The greeting through the private library.
        string greeting = Greeting.GreetingFormatter.Format(context.ApplicationSettings.GetStringSetting(_GreetingKey)
            ?? "Hello");
        _Messages?.Emit(MessageType.Info, string.Empty, greeting);

        // The data folder: a start marker, and a stop marker when the application ends.
        string folder = context.DataDirectory;
        await File.WriteAllTextAsync(Path.Combine(folder, "started.txt"), "started", cancellationToken).ConfigureAwait(false);
        _ = context.Stopping.Register(static state => File.WriteAllText(Path.Combine((string)state!, "stopping.txt"), "stopping"), folder);

        // A short job.
        _ = _Jobs?.TryStart(new JobRequest("Sample plugin warm-up", "Counts to ten.", "sampleplugin.warmup", _UiName), static job =>
        {
            for (int i = 0; i < 10; i++)
            {
                job.Progress.AddCount(1);
            }

            return ValueTask.CompletedTask;
        }, out _, out _);

        // A call of the application's command.
        if (_Commands is not null)
        {
            CounterAddParameters five = new(5);
            CommandResult<CounterValue> result = await _Commands.RunAsync(SampleCommands.CounterAdd, five, CommandOrigin
                .Plugin, _Options, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsOk)
            {
                _Messages?.Emit(MessageType.Warning, string.Empty, result.Error.Message);
            }
        }
    }
}

/// <summary>Parameters of <c>sampleplugin.emit</c>.</summary>
/// <param name="Text">The text, 1 character or more and at most the limit <c>sampleplugin.emitTextSize</c> (default
/// 1,000).</param>
public sealed record SampleEmitParameters(string Text);

/// <summary>Parameters of <c>sampleplugin.greet</c>.</summary>
/// <param name="Counter">The counter instance to greet, for example <c>1</c>: 1 to 128 letters, digits, dots, dashes,
/// or underscores.</param>
public sealed record SampleGreetParameters(string Counter);

/// <summary>The answer of <c>sampleplugin.greet</c>.</summary>
/// <param name="Text">The greeting, for example <c>Hello, counter 1</c>.</param>
public sealed record SampleGreeting(string Text);
