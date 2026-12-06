// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The named contributions and the reasons of <c>plugins.list</c> over REST: the sample plugin's items as an
/// agent reads them,
/// what the web builder records for app menu entries, status items, and Welcome content, and the start error kept in
/// the reason of
/// a plugin whose start threw.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process; test plugin folders are fresh copies in the
/// test's own
/// temporary folder.
/// Sync: the descriptions of <c>WebPluginBuilder</c> and <c>BasePluginBuilder</c> (the expected texts below), the
/// sample plugin (samples/Sample.Application.Plugin/SamplePlugin.cs), and <c>StartFailPlugin</c> and
/// <c>LongReasonPlugin</c> of
/// samples/Sample.Application.TestPlugins.PluginsPage.</remarks>
[Category("Slow")] // Slow by design: a whole application in process, for the scan and the start of its plugins.
public sealed class PluginItemsCodeTests
{
    #region Helpers

    /// <summary>The <c>plugins.list</c> entries of a running sample, cloned out of the answer.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The entries.</returns>
    private static async Task<JsonElement[]> _EntriesAsync(InProcessSample sample)
    {
        (int status, JsonDocument body) = await sample.PostCommandAsync("plugins.list", "{\"pageSize\":100}");
        using (body)
        {
            if (status != 200)
            {
                throw new InvalidOperationException(body.RootElement.GetRawText());
            }

            return [.. body.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray().Select(static entry => entry
                .Clone())];
        }
    }

    /// <summary>The entry of one plugin by its unique name.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The entry.</returns>
    private static JsonElement _Entry(JsonElement[] entries, string name) => entries.Single(entry => entry.GetProperty(
        "name").GetString() == name);

    /// <summary>The items of an entry as <c>kind|name|description</c>, in list order.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The lines.</returns>
    private static string[] _Lines(JsonElement entry) =>
        [.. entry.GetProperty("items").EnumerateArray().Select(static item => item.GetProperty("kind").GetString() + "|" + item
            .GetProperty("name").GetString()
            + "|" + item.GetProperty("description").GetString())];

    #endregion

    #region Sample plugin

    [Test]
    public async Task SamplePluginItemsAreNamedCountedAndMarkedUntrusted()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        JsonElement entry = _Entry(await _EntriesAsync(sample), "sample.plugin");
        string[] lines = _Lines(entry);
        JsonElement[] items = [.. entry.GetProperty("items").EnumerateArray()];
        string[] counts = [.. entry.GetProperty("contributions").EnumerateArray()
            .Select(static count => Invariant(
                $"{count.GetProperty("kind").GetString()}={count.GetProperty("count").GetInt32()}"))];
        string[] countedFromItems = [.. items.GroupBy(static item => item.GetProperty("kind").GetString())
            .Select(static group => Invariant($"{group.Key}={group.Count()}"))];
        string[] marks = [.. items.Select(static item => string.Join(',', item.GetProperty("untrusted").EnumerateArray().Select(
            static mark => mark.GetString())))
            .Distinct(StringComparer.Ordinal)];
        string? greet = items.Where(static item => item.GetProperty("name").GetString() == "sampleplugin.greet")
            .Select(static item => item.GetProperty("description").GetString()).SingleOrDefault();

        await Assert.That(lines).Contains("action|Say hello to this counter|Greets this counter in Messages").Because(string.Join('\n', lines));
        await Assert.That(lines).Contains("menuentry|Say hello|Say hello: runs the command sampleplugin.hello");
        await Assert.That(lines).Contains("page|sample-plugin|Plugin page");
        await Assert.That(lines).Contains("welcome|PluginWelcome|Content on the Welcome page");
        // The group holds the greeting and the limit sampleplugin.emitTextSize (the Settings page shows the limit in
        // the Limits group).
        await Assert.That(lines).Contains("settings|sampleplugin|2 settings");
        await Assert.That(greet).StartsWith("Greets the target counter");
        await Assert.That(lines.Count(static line => line.StartsWith("command|sampleplugin.", StringComparison.Ordinal))).IsEqualTo(4);
        await Assert.That(counts).IsEquivalentTo(countedFromItems, CollectionOrdering.Matching);
        await Assert.That(marks).IsEquivalentTo(["name,description"], CollectionOrdering.Matching);
    }

    #endregion

    #region Web kinds

    [Test]
    public async Task WebBuilderRecordsMenuEntriesStatusItemsAndWelcomeContentWithTheirDescriptions()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Core.PluginKinds
            .AddBuiltIn<ItemsWebPlugin>());
        await sample.AcceptLicensesAsync();

        JsonElement entry = _Entry(await _EntriesAsync(sample), "test.itemsweb");
        string[] lines = _Lines(entry);

        await Assert.That(entry.GetProperty("state").GetString()).IsEqualTo("loaded").Because(entry.GetRawText());
        await Assert.That(lines).IsEquivalentTo([
            "command|itemsweb.run|Answers done; the menu entries of the Items Web Plugin run it.",
            "action|Act on items|Runs the items command",
            "menuentry|Tools/Run|Run the items command: runs the command itemsweb.run",
            "menuentry|Tools/Act|Runs the action itemsweb.act",
            "menuentry|Idle|Idle: an entry of the app menu",
            "statusitem|itemsweb.state|Status item shown in the status bar",
            "welcome|ItemsWelcome|Content on the Welcome page",
            "welcome|ItemsWelcome|Content on the Welcome page",
        ], CollectionOrdering.Matching).Because(string.Join('\n', lines));
    }

    #endregion

    #region Start error in the reason

    [Test]
    public async Task FailedStartReasonNamesTheStartAndKeepsTheWholeMessage()
    {
        TestPluginCopy plugins = RunningSample.CopyTestPlugins("PluginsPage");
        await using InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", plugins.Set);
        await sample.AcceptLicensesAsync();

        JsonElement[] entries = await _EntriesAsync(sample);
        JsonElement startFail = _Entry(entries, "testplugins.pluginspage.startfail");
        JsonElement longReason = _Entry(entries, "testplugins.pluginspage.longreason");
        string longMessage = "long reason: " + new string('r', 1_987);

        await Assert.That(startFail.GetProperty("state").GetString()).IsEqualTo("failed");
        await Assert.That(startFail.GetProperty("reason").GetString())
            .IsEqualTo("plugin testplugins.pluginspage.startfail failed to start: StartAsync failed: InvalidOperationException: missing setting x");
        await Assert.That(longReason.GetProperty("reason").GetString()).EndsWith(": " + longMessage);
        await Assert.That(startFail.GetProperty("items").GetArrayLength()).IsEqualTo(0);
    }

    #endregion
}

/// <summary>A built-in test plugin with every description branch of the web builder: an app menu entry that runs a
/// command (with a
/// label of its own), one that names an action, one that runs nothing and has a blank label, a status item, and Welcome
/// content twice.</summary>
[PluginEntry("test.itemsweb", "Items Web Plugin", "The web contributions of every description branch.")]
public sealed class ItemsWebPlugin : ISamplePlugin
{
    /// <summary><c>itemsweb.run</c>: answers done.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("itemsweb.run", "Answers done; the menu entries of the Items Web Plugin run it.",
        CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddAction(new ActionDefinition("itemsweb.act", LocalText.Fixed("Act on items"), null, LocalText.Fixed("Runs the items command"), null,
            Run.Name, static _ => "{}"));
        builder.AddMenuEntry(new AppMenuEntry("Tools/Run", LocalText.Fixed("Run the items command"), Run.Name, null, builder.Plugin.Name));
        builder.AddMenuEntry(new AppMenuEntry("Tools/Act", LocalText.Fixed("A label the action replaces"), null, null, builder.Plugin.Name)
        {
            Action = "itemsweb.act",
        });
        builder.AddMenuEntry(new AppMenuEntry("Idle", LocalText.Fixed(" "), null, null, builder.Plugin.Name));
        _ = builder.AddStatusItem("itemsweb.state", 5, static () => null);
        builder.AddWelcomeContent<ItemsWelcome>();
        builder.AddWelcomeContent<ItemsWelcome>();
    }
}

/// <summary>The Welcome content of <see cref="ItemsWebPlugin"/>: renders nothing.</summary>
public sealed class ItemsWelcome : ComponentBase;
