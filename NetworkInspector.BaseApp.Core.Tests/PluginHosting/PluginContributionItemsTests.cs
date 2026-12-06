// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The rows of <see cref="PluginHost"/> without a composition: every contribution as an item in record order,
/// the counts
/// built from the same items, and the reason of a plugin the containment disabled.</summary>
/// <remarks>Host effect: Contained (in memory only).</remarks>
public sealed class PluginContributionItemsTests
{
    #region Helpers

    /// <summary>A scan summary of nothing.</summary>
    private static readonly PrescanSummary _Summary = new(0, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The identity of a test plugin file.</summary>
    /// <param name="name">The unique name.</param>
    /// <returns>The identity.</returns>
    private static PluginIdentity _Identity(string name) =>
        new(name, name + " UI", "A test plugin.", "1.0.0", string.Empty, ["test"], @"C:\plugins\" + name + ".dll", "Test.Entry", BuiltIn: false);

    /// <summary>A host whose scan holds one waiting plugin and whose load report holds
    /// <paramref name="record"/>.</summary>
    /// <param name="record">The record after the load.</param>
    /// <returns>The host.</returns>
    private static PluginHost _Loaded(PluginRecord record)
    {
        PluginHost host = new(new PluginScan([new ScannedPlugin(record.Identity, record.Identity.Path, PluginState
            .Waiting, null, null)], _Summary), []);
        host.SetLoaded(new PluginLoadReport([record], _Summary));
        return host;
    }

    /// <summary>A record of one plugin.</summary>
    /// <param name="name">The unique name.</param>
    /// <param name="state">The state.</param>
    /// <param name="reason">The loader's reason, or null.</param>
    /// <param name="contributions">The recorded contributions.</param>
    /// <returns>The record.</returns>
    private static PluginRecord _Record(string name, PluginState state, string? reason,
        params ContributionEntry[] contributions) =>
        new(_Identity(name), state, reason, TimeSpan.FromMilliseconds(3), contributions, null, null);

    #endregion

    #region Items and counts

    [Test]
    public async Task RowListsEveryContributionInRecordOrderAndCountsTheSameItems()
    {
        PluginHost host = _Loaded(_Record("Test.Items", PluginState.Loaded, null,
            new ContributionEntry(new ContributionKind("command"), "items.first", "Runs the first."),
            new ContributionEntry(new ContributionKind("page"), "items-page", "Items page"),
            new ContributionEntry(new ContributionKind("command"), "items.second", "Runs the second.")));

        PluginRow row = host.Rows().Single();

        await Assert.That(row.Items).IsEquivalentTo([new ContributionItem("command", "items.first", "Runs the first."),
            new ContributionItem("page", "items-page", "Items page"), new ContributionItem("command", "items.second", "Runs the second.")],
            CollectionOrdering.Matching);
        await Assert.That(row.Contributions).IsEquivalentTo([new ContributionCount("command", 2), new ContributionCount("page",
            1)],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task RowWithOneContributionHasOneItemAndOneCount()
    {
        PluginHost host = _Loaded(_Record("Test.One", PluginState.Loaded, null,
            new ContributionEntry(new ContributionKind("welcome"), "OneWelcome", "Content on the Welcome page")));

        PluginRow row = host.Rows().Single();

        await Assert.That(row.Items).IsEquivalentTo([new ContributionItem("welcome", "OneWelcome", "Content on the Welcome page")],
            CollectionOrdering.Matching);
        await Assert.That(row.Contributions).IsEquivalentTo([new ContributionCount("welcome", 1)], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task RowWithoutContributionsAndScanRowsHaveNoItems()
    {
        PluginIdentity identity = _Identity("Test.None");
        PluginHost scanned = new(new PluginScan([new ScannedPlugin(identity, identity.Path, PluginState.Waiting, null,
            null)], _Summary), []);
        PluginRow beforeLoad = scanned.Rows().Single();
        PluginRow loaded = _Loaded(_Record("Test.None", PluginState.Loaded, null)).Rows().Single();

        await Assert.That(beforeLoad.Items).IsEmpty();
        await Assert.That(beforeLoad.Contributions).IsEmpty();
        await Assert.That(loaded.Items).IsEmpty();
        await Assert.That(loaded.Contributions).IsEmpty();
    }

    [Test]
    public async Task RowBuiltWithoutItemsReadsThemAsEmpty()
    {
        PluginRow omitted = new("A", "a", "1.0.0", string.Empty, [], "a.dll", PluginState.Waiting, null, "MIT", [], null, 0,
            PluginOrigin.Setting);
        PluginRow positionalNull = new("A", "a", "1.0.0", string.Empty, [], "a.dll", PluginState.Waiting, null, "MIT", [], null, 0,
            PluginOrigin.Setting, null);

        await Assert.That(omitted.Items).IsEmpty();
        await Assert.That(positionalNull.Items).IsEmpty();
    }

    #endregion

    #region Reason of a disabled plugin

    [Test]
    public async Task FailedStartKeepsTheWholeLoaderMessageAfterTheContainmentCause()
    {
        string message = "long reason: " + new string('r', 1_987);
        string loaderReason = "StartAsync failed: InvalidOperationException: " + message;
        PluginHost host = _Loaded(_Record("Test.StartFails", PluginState.Failed, loaderReason));
        host.SetFailed("Test.StartFails", "plugin Test.StartFails failed to start");

        PluginRow row = host.Rows().Single();

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).IsEqualTo("plugin Test.StartFails failed to start: " + loaderReason);
        await Assert.That(message.Length).IsEqualTo(2_000);
    }

    [Test]
    public async Task DisableOfALoadedPluginNamesItsOwnCause()
    {
        PluginHost host = _Loaded(_Record("Test.Hangs", PluginState.Loaded, null));
        host.SetFailed("Test.Hangs", "8 calls did not return within plugins.callTimeout");

        PluginRow row = host.Rows().Single();

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).IsEqualTo("8 calls did not return within plugins.callTimeout");
    }

    [Test]
    public async Task LaterDisableKeepsTheFirstCause()
    {
        PluginHost host = _Loaded(_Record("Test.Twice", PluginState.Failed, "StartAsync failed: InvalidOperationException: missing setting x"));
        host.SetFailed("Test.Twice", "plugin Test.Twice failed to start");
        host.SetFailed("Test.Twice", "another cause");

        PluginRow row = host.Rows().Single();

        await Assert.That(row.Reason).IsEqualTo("plugin Test.Twice failed to start: StartAsync failed: InvalidOperationException: missing setting x");
    }

    [Test]
    public async Task SameCauseAndLoaderReasonIsNamedOnce()
    {
        PluginHost host = _Loaded(_Record("Test.Same", PluginState.Failed, "another part of its commit failed"));
        host.SetFailed("Test.Same", "another part of its commit failed");

        PluginRow row = host.Rows().Single();

        await Assert.That(row.Reason).IsEqualTo("another part of its commit failed");
    }

    [Test]
    public async Task EmptyLoaderReasonGivesTheCauseAlone()
    {
        PluginHost host = _Loaded(_Record("Test.Empty", PluginState.Loaded, string.Empty));
        host.SetFailed("Test.Empty", "the cause");

        PluginRow row = host.Rows().Single();

        await Assert.That(row.Reason).IsEqualTo("the cause");
    }

    [Test]
    public async Task UndisabledPluginKeepsTheLoaderReason()
    {
        PluginHost host = _Loaded(_Record("Test.Skipped", PluginState.Skipped, "not a plugin assembly"));

        PluginRow row = host.Rows().Single();

        await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(row.Reason).IsEqualTo("not a plugin assembly");
    }

    #endregion
}
