// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Contract;

/// <summary>The sample's plugin kind: every plugin of the sample implements it.</summary>
/// <remarks>Sync: docs/plugins/guide.md § 14.1 (shown there with <see cref="SamplePluginBuilder"/>).</remarks>
public interface ISamplePlugin : IPluginModule<SamplePluginBuilder>;

/// <summary>The sample's plugin builder: everything a sample plugin may contribute.</summary>
/// <remarks>Not thread-safe: the loader calls it on one thread.</remarks>
public sealed class SamplePluginBuilder : WebPluginBuilder
{
    /// <summary>Creates the builder; private so only the kind's factory creates it.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="core">The core handle.</param>
    /// <param name="web">The web handle.</param>
    private SamplePluginBuilder(PluginIdentity plugin, CoreBuilderAccess core, WebBuilderAccess web)
        : base(plugin, core, web)
    {
    }

    /// <summary>The factory the sample passes to <see cref="PluginSetup.AddKind{TPlugin, TBuilder}"/>.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="core">The core handle.</param>
    /// <param name="web">The web handle.</param>
    /// <returns>The builder.</returns>
    public static SamplePluginBuilder Create(PluginIdentity plugin, CoreBuilderAccess core, WebBuilderAccess web) =>
        new(plugin, core, web);
}

/// <summary>The owner text of the sample's declarations. Immutable.</summary>
public static class SampleOwner
{
    /// <summary>The owner.</summary>
    public const string Name = "Sample Application";
}

/// <summary>Parameters of <c>sample.counter.add</c>.</summary>
/// <param name="Amount">The amount to add; required.</param>
public sealed record CounterAddParameters(int Amount);

/// <summary>Parameters of <c>sample.counter.reset</c>.</summary>
/// <param name="Counter">The counter instance the reset is run for, for example <c>1</c>; it must exist. Every counter
/// view shows the
/// one sample counter, so any counter resets that value. Null resets it without naming a counter.</param>
public sealed record CounterResetParameters(string? Counter = null);

/// <summary>The counter value.</summary>
/// <param name="Value">The value.</param>
public sealed record CounterValue(long Value);

/// <summary>The answer of <c>sample.demo.start</c>.</summary>
/// <param name="JobId">The id of the started job.</param>
public sealed record DemoStarted(long JobId);

/// <summary>Parameters of <c>sample.page.add</c>.</summary>
/// <param name="Id">The page id; one of the ids the sample registered a view for (<c>counter-2</c>,
/// <c>long-title</c>).</param>
/// <param name="Title">The title, 1 to 200 characters.</param>
/// <param name="Icon">The icon name, or null for <c>file-plus</c>; any name is passed through (the shell shows the
/// neutral icon for an
/// unknown one).</param>
public sealed record SamplePageAddParameters(string Id, string Title, string? Icon = null);

/// <summary>Parameters of <c>sample.page.remove</c>.</summary>
/// <param name="Id">The page id.</param>
public sealed record SamplePageRemoveParameters(string Id);

/// <summary>Parameters of <c>sample.counter.burst</c>.</summary>
/// <param name="PerSecond">Changes per second, 1 to 100,000.</param>
/// <param name="Seconds">Duration in seconds, 1 to 10.</param>
public sealed record CounterBurstParameters(int PerSecond, int Seconds);

/// <summary>The sample's commands, in the contract so plugins can run them. Immutable.</summary>
public static class SampleCommands
{
    /// <summary><c>sample.counter.add</c>: adds an amount to the counter.</summary>
    public static CommandDefinition<CounterAddParameters, CounterValue> CounterAdd { get; } = new("sample.counter.add",
        "Adds an amount to the sample counter.", CommandKind.Change, examples: [new CommandExample("Add two", "{\"amount\":2}")]);

    /// <summary><c>sample.counter.fail</c>: fails on purpose.</summary>
    public static CommandDefinition<NoParameters, Done> CounterFail { get; } = new("sample.counter.fail",
        "Fails on purpose to show how errors reach agents.", CommandKind.Change);

    /// <summary><c>sample.counter.reset</c>: sets the counter to 0; the action <c>sample.counter.reset</c> of the
    /// subject kind
    /// <c>counter</c> runs it with the counter of its subject.</summary>
    public static CommandDefinition<CounterResetParameters, CounterValue> CounterReset { get; } = new("sample.counter.reset",
        "Sets the sample counter to 0; counter names the counter instance it is run for (it must exist), for example 1.", CommandKind.Change,
        validate: static parameters => parameters.Counter is null || TargetInstanceId.TryParse("counter:" + parameters.Counter,
            out _, out _)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters,
                "counter is not an instance text: 1 to 128 letters, digits, dots, dashes, or underscores.", "counter"),
        examples: [new CommandExample("Reset counter 1", "{\"counter\":\"1\"}")]);

    /// <summary><c>sample.counter.burst</c>: changes the counter many times per second for a few seconds (a
    /// refresh-cost test hook).</summary>
    public static CommandDefinition<CounterBurstParameters, CounterValue> CounterBurst { get; } = new("sample.counter.burst",
        "Adds 1 to the counter perSecond times per second for the given seconds; holds the application queue meanwhile.", CommandKind.Change,
        validate: static parameters => parameters switch
        {
            { PerSecond: < 1 or > 100_000 } => new CommandError(CommandErrorCode.InvalidParameters, "perSecond must be 1 to 100000.", "perSecond"),
            { Seconds: < 1 or > 10 } => new CommandError(CommandErrorCode.InvalidParameters, "seconds must be 1 to 10.", "seconds"),
            _ => null,
        });

    /// <summary><c>sample.page.add</c>: adds a page the sample registered a view for.</summary>
    public static CommandDefinition<SamplePageAddParameters, Done> PageAdd { get; } = new("sample.page.add",
        "Adds one of the sample's run-time pages (counter-2 or long-title) with a title and an optional icon.", CommandKind.Change);

    /// <summary><c>sample.page.remove</c>: removes a page the sample added.</summary>
    public static CommandDefinition<SamplePageRemoveParameters, Done> PageRemove { get; } = new("sample.page.remove",
        "Removes a run-time page of the sample.", CommandKind.Change);

    /// <summary><c>sample.instance.end</c>: ends a counter instance (its scope and its Settings tab go).</summary>
    public static CommandDefinition<SampleInstanceParameters, Done> InstanceEnd { get; } = new("sample.instance.end",
        "Ends the counter instance counter:<instance>; its settings scope ends with it.", CommandKind.Change);

    /// <summary><c>sample.instance.step</c>: reads <c>sample.counter.step</c> straight from the sample's own settings
    /// manager of a
    /// counter (counter 2), not through the base; NotFound for a counter without one.</summary>
    public static CommandDefinition<SampleInstanceParameters, SampleInstanceStep> InstanceStep { get; } = new("sample.instance.step",
        "Reads the step of a counter from the sample's own settings manager (counter 2 has one): value and pending value.", CommandKind.Read);

    /// <summary><c>sample.demo.start</c>: starts the job Demo, which counts until it is stopped.</summary>
    public static CommandDefinition<NoParameters, DemoStarted> DemoStart { get; } = new("sample.demo.start",
        "Starts the job Demo, which counts one step every 100 ms until it is cancelled.", CommandKind.Change);
}

/// <summary>The commands of the Gallery's entry list: each runs on one entry, the target <c>entry:&lt;number&gt;</c> (1
/// to 100,000),
/// so the command log names the entry. Immutable.</summary>
/// <remarks>The Gallery adds an entry's target when one of its tools runs, not 100,000 targets at start. Both commands
/// are demos
/// that answer done; the entry stays in the list.</remarks>
public static class SampleEntryCommands
{
    /// <summary>The target kind of a Gallery entry.</summary>
    public const string Kind = "entry";

    /// <summary><c>sample.entry.restart</c>: restarts one entry of the Gallery (a demo: answers done).</summary>
    public static CommandDefinition<NoParameters, Done> Restart { get; } = new("sample.entry.restart",
        "Restarts the Gallery entry entry:<number> (a demo: answers done).", CommandKind.Change, targetKind: Kind);

    /// <summary><c>sample.entry.remove</c>: removes one entry of the Gallery (a demo: answers done, the entry
    /// stays).</summary>
    public static CommandDefinition<NoParameters, Done> Remove { get; } = new("sample.entry.remove",
        "Removes the Gallery entry entry:<number> (a demo: answers done; the entry stays in the list).", CommandKind.Change, targetKind: Kind);
}

/// <summary>The sample's shared view state (UI state part <c>sample.view</c>): a title and named counters.</summary>
/// <param name="Title">The title the Counter page shows.</param>
/// <param name="Counters">The named counters, in creation order.</param>
public sealed record SampleViewState(string Title, IReadOnlyList<NamedCounter> Counters);

/// <summary>One named counter.</summary>
/// <param name="Name">The name.</param>
/// <param name="Value">The value.</param>
public sealed record NamedCounter(string Name, long Value);

/// <summary>Parameters of the rename popup.</summary>
/// <param name="Name">The name it starts with.</param>
public sealed record RenameParameters(string Name);

/// <summary>The answer of the rename popup; the parameters of <c>sample.counter.rename</c>.</summary>
/// <param name="Name">The new title, 1 to 100 characters.</param>
public sealed record RenameResult(string Name);

/// <summary>The answer of the <c>New counter</c> form; the parameters of <c>sample.counter.create</c>.
/// Sync: the field keys <c>sample.counter.name</c> and <c>sample.counter.startValue</c> of the form's declarations.
/// </summary>
/// <param name="Name">The counter's name.</param>
/// <param name="StartValue">Its start value, 0 to 1,000,000.</param>
public sealed record NewCounterResult(string Name, long StartValue);

/// <summary>Parameters of <c>sample.counter.remove</c>.</summary>
/// <param name="Name">The name of the counter to remove, 1 to 100 characters.</param>
public sealed record CounterRemoveParameters(string Name);

/// <summary>Parameters of <c>sample.import</c>.</summary>
/// <param name="Paths">Files to import; each must exist and pass the agent file rule.</param>
public sealed record SampleImportParameters(IReadOnlyList<string> Paths);

/// <summary>The answer of <c>sample.import</c>.</summary>
/// <param name="Imported">How many files were imported.</param>
public sealed record SampleImportResult(int Imported);

/// <summary>Parameters of <c>sample.job.count</c>.</summary>
/// <param name="To">The target, 1 to 1,000,000; 0 counts without a total until stopped.</param>
/// <param name="StepMilliseconds">Time per step, 1 to 10,000 ms.</param>
/// <param name="Counter">The counter the job counts for (its job and its message name the instance <c>counter:{n}</c>),
/// 1 or more, or
/// null for none.</param>
public sealed record SampleCountParameters(int To, int StepMilliseconds, int? Counter = null);

/// <summary>The popup-related commands of the sample.</summary>
public static class SamplePopupCommands
{
    /// <summary><c>sample.counter.rename</c>: sets the title of the sample view.</summary>
    public static CommandDefinition<RenameResult, Done> CounterRename { get; } = new("sample.counter.rename",
        "Sets the title of the sample view (1 to 100 characters).", CommandKind.Change,
        validate: static parameters => parameters.Name.Length is < 1 or > 100
            ? new CommandError(CommandErrorCode.InvalidParameters, "name must have 1 to 100 characters.", "name")
            : null);

    /// <summary><c>sample.counter.create</c>: adds a named counter.</summary>
    public static CommandDefinition<NewCounterResult, Done> CounterCreate { get; } = new("sample.counter.create",
        "Adds a named counter with a start value.", CommandKind.Change,
        validate: static parameters => parameters.Name.Length is < 1 or > 100
            ? new CommandError(CommandErrorCode.InvalidParameters, "name must have 1 to 100 characters.", "name")
            : null);

    /// <summary><c>sample.counter.remove</c>: removes the first named counter of a name.</summary>
    public static CommandDefinition<CounterRemoveParameters, Done> CounterRemove { get; } = new("sample.counter.remove",
        "Removes the first named counter with the given name; NotFound when there is none.", CommandKind.Change,
        validate: static parameters => parameters.Name.Length is < 1 or > 100
            ? new CommandError(CommandErrorCode.InvalidParameters, "name must have 1 to 100 characters.", "name")
            : null);

    /// <summary><c>sample.import</c>: imports files (each must exist and pass the agent file rule).</summary>
    public static CommandDefinition<SampleImportParameters, SampleImportResult> Import { get; } = new("sample.import",
        "Imports the given files; an agent's path outside access.agentReadFolders is refused while the restriction is on.", CommandKind.Change);

    /// <summary><c>sample.job.count</c>: starts a job that counts to a target.</summary>
    public static CommandDefinition<SampleCountParameters, DemoStarted> JobCount { get; } = new("sample.job.count",
        "Starts the job 'Count to {to}' that adds one per step until the target or a cancel; counter names its instance.", CommandKind.Change,
        validate: static parameters => parameters switch
        {
            { To: < 0 or > 1_000_000 } => new CommandError(CommandErrorCode.InvalidParameters, "to must be 0 to 1000000.", "to"),
            { StepMilliseconds: < 1 or > 10_000 } => new CommandError(CommandErrorCode.InvalidParameters, "stepMilliseconds must be 1 to 10000.",
                "stepMilliseconds"),
            { Counter: < 1 } => new CommandError(CommandErrorCode.InvalidParameters, "counter must be 1 or more.", "counter"),
            _ => null,
        });

    /// <summary><c>sample.job.longStatus</c>: starts a job whose status text has 1,000,000 characters, so a person sees
    /// how the Jobs
    /// page, its details, and <c>jobs.list</c> keep a very long status within <c>jobs.textLength</c>.</summary>
    public static CommandDefinition<NoParameters, DemoStarted> JobLongStatus { get; } = new("sample.job.longStatus",
        "Starts the job 'Very long status', which reports a status of 1,000,000 characters for 5 s, then completes.", CommandKind.Change);
}

/// <summary>The answer of <c>sample.instance.step</c>: what the sample's own manager of a counter holds.</summary>
/// <param name="Step">The value of <c>sample.counter.step</c>.</param>
/// <param name="PendingStep">The pending value, or null when nothing is pending.</param>
public sealed record SampleInstanceStep(long Step, long? PendingStep);

/// <summary>Parameters of <c>sample.instance.end</c>.</summary>
/// <param name="Instance">The instance text, for example <c>2</c>.</param>
public sealed record SampleInstanceParameters(string Instance);

/// <summary>Parameters of <c>sample.messages.emit</c>.</summary>
/// <param name="Text">The text.</param>
/// <param name="Count">How many, 1 to 100,000.</param>
/// <param name="Distinct">False emits <paramref name="Text"/> again and again (one row, counted); true emits
/// <c>text 1</c> … <c>text n</c>.</param>
/// <param name="Type">The message type: <c>info</c> (the default), <c>warning</c>, or <c>error</c>.</param>
/// <param name="Exception">Whether each message carries an exception (its text shows in the message's details).</param>
public sealed record SampleMessagesEmitParameters(string Text, int Count, bool Distinct = false, string Type = "info",
    bool Exception = false);

/// <summary>Parameters of <c>sample.secret.set</c>.</summary>
/// <param name="Secret">The secret; the command log stores it masked.</param>
public sealed record SampleSecretParameters([property: CommandSecret] string Secret);

/// <summary>The sample's message and secret commands.</summary>
public static class SampleExtraCommands
{
    /// <summary><c>sample.messages.emit</c>: emits messages of one type, with or without an exception.</summary>
    public static CommandDefinition<SampleMessagesEmitParameters, Done> MessagesEmit { get; } = new("sample.messages.emit",
        "Emits messages of type info (default), warning, or error, optionally with an exception: one text count times (one counted row), "
        + "or distinct texts text 1 to text n.", CommandKind.Change,
        validate: static parameters => parameters switch
        {
            { Count: < 1 or > 100_000 } => new CommandError(CommandErrorCode.InvalidParameters, "count must be 1 to 100000.", "count"),
            { Text.Length: 0 } => new CommandError(CommandErrorCode.InvalidParameters, "text must not be empty.", "text"),
            { Type: not ("info" or "warning" or "error") } => new CommandError(CommandErrorCode.InvalidParameters,
                "type must be info, warning, or error.", "type"),
            _ => null,
        });

    /// <summary><c>sample.job.fail</c>: starts a job that fails after three steps.</summary>
    public static CommandDefinition<NoParameters, DemoStarted> JobFail { get; } = new("sample.job.fail",
        "Starts the job 'Failing demo', which fails with a message after three steps of 100 ms.", CommandKind.Change);

    /// <summary><c>sample.secret.set</c>: takes a secret the command log masks.</summary>
    public static CommandDefinition<SampleSecretParameters, Done> SecretSet { get; } = new("sample.secret.set",
        "Takes a secret; the command log shows it as ***.", CommandKind.Change);
}
