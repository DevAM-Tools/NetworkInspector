// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Actions;

/// <summary>Actions as the base, the application, and plugins define them: the order and the owners for a subject, a
/// second
/// definition of an id, an undeclared subject kind, and a command that does not exist.</summary>
/// <remarks>Host effect: contained. The sample runs in process on a loopback port the system picks; the plugins load
/// from the copies of
/// their folders in the build output.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process and loads plugins.
public sealed class ActionDefinitionTests
{
    #region Helpers

    /// <summary>The unique name of the test plugin that defines <c>sample.counter.reset</c> again.</summary>
    private const string _DuplicatePlugin = "testplugins.duplicateaction";

    /// <summary>The unique name of the test plugin whose action names the subject kind <c>nosuch</c>.</summary>
    private const string _UnknownKindPlugin = "testplugins.unknownkind";

    /// <summary>Counter 1 of the sample.</summary>
    private static readonly Subject _CounterOne = new("counter", "1");

    /// <summary>The <c>--set</c> arguments that load the plugins of one copied folder.</summary>
    /// <param name="folder">The folder name below <c>TestPlugins</c>.</param>
    /// <returns>The arguments.</returns>
    private static string[] _Plugins(string folder) => ["--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of(
        folder))];

    /// <summary>Builds the sample with <paramref name="configure"/> and runs it until it ends; a refused start ends at
    /// once.</summary>
    /// <param name="configure">The extra configuration.</param>
    /// <returns>The exit code and standard error.</returns>
    private static async Task<(int Code, string Error)> _RunRefusedAsync(Action<BaseApplicationBuilder> configure)
    {
        using TempFolder folder = new();
        BaseApp app = InProcessSample.Build(folder.Combine("s"), configure);
        StringWriter output = new();
        StringWriter error = new();
        HostSeams seams = new(TextWriter.Synchronized(output), TextWriter.Synchronized(error), TextReader.Null,
            new NoBrowser(), TimeProvider.System,
            OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, null);
        using CancellationTokenSource stop = new(TimeSpan.FromSeconds(30));
        int code = await Task.Run(() => app.RunAsync(seams, stop.Token));
        return (code, error.ToString());
    }

    /// <summary>The row of one plugin.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(InProcessSample sample, string name) => sample.Composition.Plugins.Rows().Single(
        row => row.Name == name);

    /// <summary>The value of the <c>counter</c> member of an action's parameters.</summary>
    /// <param name="parameters">The parameters as JSON text.</param>
    /// <returns>The value, or null when the member is missing.</returns>
    private static string? _CounterOf(string parameters)
    {
        using JsonDocument document = JsonDocument.Parse(parameters);
        return document.RootElement.TryGetProperty("counter", out JsonElement counter)
            ? counter.GetString()
            : null;
    }

    #endregion

    [Test]
    [Property("Card", "TEST-ACTION-DEFINE")]
    public async Task SampleActionComesBeforeThePluginActionEachWithOwnerAndCounter()
    {
        // The sample plugin loads from the sample's own plugin folder in the build output. The base's action without a
        // subject kind,
        // base.jobs.clearEnded, must never show for a counter, and actions.list must name it with owner Base.
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        IReadOnlyList<SubjectAction> actions = sample.Composition.Actions.ForSubject(_CounterOne);
        SubjectAction reset = actions[0];
        using JsonDocument listed = (await sample.SendAsync(HttpMethod.Post, "/api/commands/actions.list", "{}")).Json();
        JsonElement clearEnded = listed.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Single(static row => row.GetProperty("id").GetString() == "base.jobs.clearEnded");

        await Assert.That(actions.Select(static action => action.Definition.Id)).IsEquivalentTo(["sample.counter.reset", "sample.plugin.greet"],
            CollectionOrdering.Matching);
        await Assert.That(actions.Select(static action => action.Owner)).IsEquivalentTo(["Sample Application", "Sample plugin"], CollectionOrdering
            .Matching);
        await Assert.That(actions.Select(static action => _CounterOf(action.Parameters) ?? "missing")).IsEquivalentTo(["1",
            "1"]);
        await Assert.That(reset.Definition.Label.Resolve(sample.Composition.Texts, "en")).IsEqualTo("Reset to 0");
        await Assert.That(reset.Definition.Icon).IsEqualTo(Icons.Rotate);
        await Assert.That(reset.Definition.Tooltip.Resolve(sample.Composition.Texts, "en")).IsEqualTo("Reset this counter to 0");
        await Assert.That(reset.Definition.CommandName).IsEqualTo("sample.counter.reset");
        await Assert.That(reset.Definition.Check).IsNotNull();
        await Assert.That(actions.Any(static action => action.Definition.Id == "base.jobs.clearEnded")).IsFalse();
        await Assert.That(clearEnded.GetProperty("owner").GetString()).IsEqualTo("Base");
        await Assert.That(clearEnded.GetProperty("kind").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(clearEnded.GetProperty("command").GetString()).IsEqualTo("jobs.clearEnded");
        await Assert.That(clearEnded.GetProperty("label").GetString()).IsEqualTo("Clear ended jobs");
    }

    [Test]
    [Property("Card", "TEST-ACTION-DEFINE-DUPLICATE")]
    public async Task SecondDefinitionFailsThePluginNamingBothOwnersAndTheFirstStillRuns()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: _Plugins("AgentTestPlugin"));
        await sample.AcceptLicensesAsync();

        // The sample's own plugin loads too (its greeting is a second action for counters): only the reset matters
        // here.
        PluginRow duplicate = _Row(sample, _DuplicatePlugin);
        SubjectAction[] resets = [.. sample.Composition.Actions.ForSubject(_CounterOne)
            .Where(static action => action.Definition.Id == "sample.counter.reset")];
        SubjectAction reset = resets[0];
        JsonCommandAnswer ran = await sample.Composition.Commands.RunJsonAsync(reset.Definition.CommandName,
            Encoding.UTF8.GetBytes(reset.Parameters), CommandOrigin.Ui, new(), CancellationToken.None);
        JsonCommandAnswer pluginCommand = await sample.Composition.Commands.RunJsonAsync("testplugins.duplicateaction.hello", "{}"u8.ToArray(),
            CommandOrigin.Ui, new(), CancellationToken.None);

        await Assert.That(duplicate.State).IsEqualTo(PluginState.Failed);
        await Assert.That(duplicate.Reason).Contains("sample.counter.reset");
        await Assert.That(duplicate.Reason).Contains("Duplicate Action Plugin");
        await Assert.That(duplicate.Reason).Contains("Sample Application");
        await Assert.That(resets.Length).IsEqualTo(1);
        await Assert.That(reset.Owner).IsEqualTo("Sample Application");
        await Assert.That(ran.Ok).IsTrue().Because(ran.Error?.Message ?? string.Empty);
        await Assert.That(pluginCommand.Error?.Code).IsEqualTo(CommandErrorCode.UnknownCommand);
        await Assert.That(sample.Composition.Actions.Read(null).Any(static entry => entry.Definition.Id == "testplugins.duplicateaction.other"))
            .IsFalse();
        await Assert.That(sample.Composition.Actions.IsDeclared("duplicatething")).IsFalse();
    }

    [Test]
    [Property("Card", "TEST-ACTION-DEFINE-DUPLICATE")]
    public async Task ActionNamingAMissingCommandRefusesTheStartNamingTheCommand()
    {
        (int code, string error) = await _RunRefusedAsync(static builder => builder.Actions.AddAction(
            new ActionDefinition("sample.counter.nothing",
            LocalText.Fixed("Nothing"), null, LocalText.Fixed("Runs nothing"), "counter", "sample.counter.nosuch", static _ => "{}")));

        await Assert.That(code).IsEqualTo(ExitCodes.Failed);
        await Assert.That(error).Contains("sample.counter.nosuch");
    }

    [Test]
    [Property("Card", "TEST-ACTION-SUBJECT-UNKNOWN")]
    public async Task ApplicationActionForAnUndeclaredKindRefusesTheStart()
    {
        (int code, string error) = await _RunRefusedAsync(static builder => builder.Actions.AddAction(
            new ActionDefinition("sample.nosuch.reset",
            LocalText.Fixed("Reset"), null, LocalText.Fixed("Resets"), "nosuch", SampleCommands.CounterReset.Name, static _ => "{}")));

        await Assert.That(code).IsEqualTo(ExitCodes.Failed);
        await Assert.That(error).Contains("Subject kind nosuch is not declared.");
    }

    [Test]
    [Property("Card", "TEST-ACTION-SUBJECT-UNKNOWN")]
    public async Task PluginActionForAnUndeclaredKindFailsThePluginAndAnUndeclaredSubjectShowsNothingWithOneWarning()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: _Plugins("AgentTestPlugin"));
        await sample.AcceptLicensesAsync();

        PluginRow unknown = _Row(sample, _UnknownKindPlugin);
        IReadOnlyList<SubjectAction> first = sample.Composition.Actions.ForSubject(new Subject("nosuch", "1"));
        IReadOnlyList<SubjectAction> second = sample.Composition.Actions.ForSubject(new Subject("nosuch", "2"));
        MessageEntry[] warnings = [.. MessageReads.ReadAll(sample.Composition.Messages)
            .Where(static message => message.Type == MessageType.Warning && message.Text.Contains("nosuch", StringComparison
                .Ordinal))];

        await Assert.That(unknown.State).IsEqualTo(PluginState.Failed);
        await Assert.That(unknown.Reason).Contains("Subject kind nosuch is not declared.");
        await Assert.That(first).IsEmpty();
        await Assert.That(second).IsEmpty();
        await Assert.That(warnings.Length).IsEqualTo(1);
    }

    [Test]
    [Property("Card", "TEST-ACTION-SUBJECT-UNKNOWN")]
    public async Task DeclaringTheBaseKindJobAgainIsRefusedNamingBothOwners()
    {
        using TempFolder folder = new();
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--settings-path", folder.Combine("s"), "--no-browser"],
            SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);

        ArgumentException refused = (await Assert.That(() => builder.Actions.AddSubjectKind("job", LocalText.Fixed("Job")))
            .Throws<ArgumentException>())!;

        await Assert.That(refused.Message).Contains("job");
        await Assert.That(refused.Message).Contains("Sample Application");
        await Assert.That(refused.Message).Contains("Base");
    }
}
