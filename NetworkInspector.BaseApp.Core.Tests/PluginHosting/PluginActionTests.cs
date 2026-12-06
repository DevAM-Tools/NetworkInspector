// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The subject kinds and actions of a plugin builder: staged and checked in the configure call, published by
/// the commit
/// after the plugin's commands, refused as a whole.</summary>
internal sealed class PluginActionTests
{
    #region Helpers

    /// <summary>Composes with the given built-ins, accepts, and loads.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">Adds the built-ins.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ComposeAsync(TempFolder folder, Action<PluginKindRegistry> plugins)
    {
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder => TestComposition.WithTestKind(
            builder, plugins));
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    /// <summary>The row of a plugin.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(CoreComposition core, string name) => core.Plugins.Rows().Single(row => row.Name
        == name);

    #endregion

    [Test]
    public async Task CommitPublishesKindsAndActionsThatNameThePluginsOwnCommand()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<ActionPlugin>());

        PluginRow row = _Row(core, "Test.Action");
        IReadOnlyList<SubjectAction> jobs = core.Actions.ForSubject(new Subject("job", "1"));
        IReadOnlyList<ActionEntry> things = core.Actions.Read("thing");

        await Assert.That(row.State).IsEqualTo(PluginState.Loaded).Because(row.Reason ?? string.Empty);
        await Assert.That(jobs.Single().Definition).IsSameReferenceAs(core.Actions.Read("job").Single().Definition);
        await Assert.That(jobs.Single().Owner).IsEqualTo("Action Plugin");
        await Assert.That(jobs.Single().PluginUiName).IsEqualTo("Action Plugin");
        await Assert.That(core.Actions.Read("job").Single().PluginName).IsEqualTo("Test.Action");
        await Assert.That(things.Single().Definition.Id).IsEqualTo("action.thing");
        await Assert.That(core.Actions.IsDeclared("thing")).IsTrue();
        await Assert.That(row.Contributions).Contains(new ContributionCount("action", 2));
        await Assert.That(row.Contributions).Contains(new ContributionCount("subjectkind", 1));
    }

    [Test]
    [Arguments("Test.ActionKindTwice", "The subject kind twice is declared twice by Action Kind Twice Plugin.")]
    [Arguments("Test.ActionBadKind", "The subject kind 'Bad Kind' is not a lower-case letter followed by lower-case letters and digits")]
    [Arguments("Test.ActionTwice", "The action action.twice is defined twice by Action Twice Plugin.")]
    [Arguments("Test.ActionBadId", "The action id 'Bad' is not 2 or more dot-separated parts")]
    public async Task ConfigureRefusesABrokenOrRepeatedKindOrAction(string plugin, string sentence)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds =>
        {
            kinds.AddBuiltIn<ActionKindTwicePlugin>();
            kinds.AddBuiltIn<ActionBadKindPlugin>();
            kinds.AddBuiltIn<ActionTwicePlugin>();
            kinds.AddBuiltIn<ActionBadIdPlugin>();
        });

        PluginRow row = _Row(core, plugin);

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).Contains(sentence);
        await Assert.That(core.Actions.IsDeclared("twice")).IsFalse();
        await Assert.That(core.Actions.Read(null).Where(static entry => entry.PluginName is not null)).IsEmpty();
    }

    [Test]
    public async Task ActionNamingAMissingCommandFailsTheCommitAndPublishesNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<ActionMissingCommandPlugin>());

        PluginRow row = _Row(core, "Test.ActionMissingCommand");
        JsonCommandAnswer own = await core.Commands.Run("missing.own");

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).Contains("The action missing.action of Action Missing Command Plugin names the command missing.nosuch, which does not exist.");
        await Assert.That(Expect.Error(own).Code).IsEqualTo(CommandErrorCode.UnknownCommand);
        await Assert.That(core.Actions.Read(null).Where(static entry => entry.PluginName is not null)).IsEmpty();
    }
}
