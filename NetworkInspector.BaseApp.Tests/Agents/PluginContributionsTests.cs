// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The named contributions of <c>plugins.list</c>: every kind a plugin can add is counted and listed with a
/// name and a
/// description of its own.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process with a fresh copy of the test plugin folder
/// <c>PluginsPage</c>
/// (samples/Sample.Application.TestPlugins.PluginsPage).
/// Sync: the kind ids the base records (BasePluginBuilder and WebPluginBuilder),
/// <c>EveryKindPlugin</c> and <c>TwoCommandsPlugin</c> of that assembly (their names and contributions).</remarks>
[Category("Slow")] // Slow by design: a whole application in process, for the scan and the start of its plugins.
public sealed class PluginContributionsTests
{
    /// <summary>The plugin with exactly one contribution of every kind.</summary>
    private const string _EveryKind = "testplugins.pluginspage.everykind";

    /// <summary>The plugin with exactly two commands.</summary>
    private const string _TwoCommands = "testplugins.pluginspage.twocommands";

    /// <summary>The ids of the fifteen kinds, as <c>plugins.list</c> writes them: command, page, popup, widget,
    /// settings group, status
    /// field, status item, app menu entry, app menu submenu, action, subject kind, close line, closing work, Welcome
    /// content, texts.</summary>
    private static readonly string[] _Kinds =
        ["command", "page", "popup", "widget", "settings", "status", "statusitem", "menuentry", "menusubmenu", "action", "subjectkind", "closeimpact",
            "closingwork", "welcome", "texts"];

    /// <summary>The counts of one entry as <c>kind=count</c>, sorted.</summary>
    /// <param name="entry">The <c>plugins.list</c> entry.</param>
    /// <returns>The counts.</returns>
    private static string[] _Counts(JsonElement entry) =>
        [.. entry.GetProperty("contributions").EnumerateArray()
            .Select(static count => Invariant(
                $"{count.GetProperty("kind").GetString()}={count.GetProperty("count").GetInt32()}"))
            .Order(StringComparer.Ordinal)];

    /// <summary>The items of one entry as <c>kind|name|description</c>; empty when the entry has no
    /// <c>items</c>.</summary>
    /// <param name="entry">The <c>plugins.list</c> entry.</param>
    /// <returns>The items in list order.</returns>
    private static (string Kind, string Name, string Description)[] _Items(JsonElement entry) => entry.TryGetProperty(
        "items", out JsonElement items)
        ? [.. items.EnumerateArray().Select(static item => (item.GetProperty("kind").GetString() ?? string.Empty,
            item.GetProperty("name").GetString() ?? string.Empty, item.GetProperty("description").GetString() ?? string.Empty))]
        : [];

    [Test, Property("Card", "TEST-PLUGIN-CONTRIBUTIONS-KINDS")]
    public async Task EveryKindIsCountedOnceWithANameAndADescriptionAndTwoCommandsCountTwo()
    {
        TestPluginCopy plugins = RunningSample.CopyTestPlugins("PluginsPage");
        await using InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", plugins.Set);
        await sample.AcceptLicensesAsync();

        (int status, JsonDocument body) = await sample.PostCommandAsync("plugins.list", "{\"pageSize\":100}");
        using (body)
        {
            JsonElement[] entries = [.. body.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray().Select(
                static entry => entry.Clone())];
            JsonElement everyKind = entries.Single(static entry => entry.GetProperty("name").GetString() == _EveryKind);
            JsonElement twoCommands = entries.Single(static entry => entry.GetProperty("name").GetString() == _TwoCommands);

            // The fourteen kinds of the first plugin, each counted once and listed once with a name and its own
            // description.
            string[] everyCounts = _Counts(everyKind);
            (string Kind, string Name, string Description)[] everyItems = _Items(everyKind);
            List<string> unnamed = [];
            foreach ((string kind, string name, string description) in everyItems)
            {
                if (name.Length == 0 || description.Length == 0 || description == name || description == kind)
                {
                    unnamed.Add(Invariant($"{kind}|{name}|{description}"));
                }
            }

            // The second plugin: one kind, command, counted twice and listed twice.
            string[] twoCounts = _Counts(twoCommands);
            (string Kind, string Name, string Description)[] twoItems = _Items(twoCommands);

            await Assert.That(status).IsEqualTo(200);
            await Assert.That(everyCounts).IsEquivalentTo(_Kinds.Select(static kind => kind + "=1").Order(StringComparer
                .Ordinal), CollectionOrdering.Matching)
                .Because(string.Join(", ", everyCounts));
            await Assert.That(everyItems.Select(static item => item.Kind).Order(StringComparer.Ordinal))
                .IsEquivalentTo(_Kinds.Order(StringComparer.Ordinal), CollectionOrdering.Matching)
                .Because("one item per kind: " + string.Join(", ", everyItems.Select(static item => item.Kind)));
            await Assert.That(unnamed).IsEmpty().Because(string.Join(", ", unnamed));
            await Assert.That(twoCounts).IsEquivalentTo(["command=2"], CollectionOrdering.Matching).Because(string.Join(", ",
                twoCounts));
            await Assert.That(twoItems.Select(static item => item.Kind + "|" + item.Name))
                .IsEquivalentTo(["command|pluginspage.twocommands.first", "command|pluginspage.twocommands.second"], CollectionOrdering.Matching);
        }
    }
}
