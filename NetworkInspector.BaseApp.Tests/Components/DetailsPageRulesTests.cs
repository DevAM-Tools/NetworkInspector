// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The shared rules of the base list pages with a details panel: the Details tool by open state and selection,
/// its guards,
/// Details in the menu of each entry, and the gone mark after the list dropped its selection.</summary>
public sealed class DetailsPageRulesTests
{
    #region Details tool

    [Test]
    public async Task ClosedWithASelectionTheToolOffersToShowTheDetails()
    {
        Tool tool = DetailsPageRules.DetailsTool(new(), open: false, selected: true, static () => Task.CompletedTask);

        await Assert.That(tool.Id).IsEqualTo("details");
        await Assert.That(tool.Label).IsEqualTo("Details");
        await Assert.That(tool.Icon).IsEqualTo(Icons.About);
        await Assert.That(tool.Tooltip).IsEqualTo("Show the details of the selected entry");
        await Assert.That(tool.State!()).IsEqualTo(new ToolState(true, null,
            false)); // Non-null: the rule always sets a state.
    }

    [Test]
    public async Task OpenTheToolIsPressedAndOffersToHideTheDetails()
    {
        Tool tool = DetailsPageRules.DetailsTool(new(), open: true, selected: true, static () => Task.CompletedTask);

        await Assert.That(tool.Tooltip).IsEqualTo("Hide the details");
        await Assert.That(tool.State!()).IsEqualTo(new ToolState(true, null,
            true)); // Non-null: the rule always sets a state.
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WithoutASelectionTheToolIsDisabledWithItsReasonAndKeepsThePressedState(bool open)
    {
        Tool tool = DetailsPageRules.DetailsTool(new(), open, selected: false, static () => Task.CompletedTask);

        await Assert.That(tool.State!()).IsEqualTo(new ToolState(false, "Select an entry first", open)); // Non-null: always set.
    }

    [Test]
    public async Task TheToolRunsTheToggleItWasGiven()
    {
        int runs = 0;
        Tool tool = DetailsPageRules.DetailsTool(new(), open: false, selected: true, () =>
        {
            runs++;
            return Task.CompletedTask;
        });

        await tool.Run();

        await Assert.That(runs).IsEqualTo(1);
    }

    [Test]
    public async Task GermanToolSpeaksOfEinzelheiten()
    {
        Tool closed = DetailsPageRules.DetailsTool(new BaseTextsGerman(), open: false, selected: true, static () => Task
            .CompletedTask);
        Tool open = DetailsPageRules.DetailsTool(new BaseTextsGerman(), open: true, selected: true, static () => Task
            .CompletedTask);

        await Assert.That(closed.Label).IsEqualTo("Einzelheiten");
        await Assert.That(closed.Tooltip).IsEqualTo("Einzelheiten des gewählten Eintrags zeigen");
        await Assert.That(open.Tooltip).IsEqualTo("Einzelheiten ausblenden");
    }

    [Test]
    public async Task MissingTextsOrToggleAreRefused()
    {
        await Assert.That(() => DetailsPageRules.DetailsTool(null!, false, true, static () => Task.CompletedTask))
            .Throws<ArgumentNullException>();
        await Assert.That(() => DetailsPageRules.DetailsTool(new(), false, true, null!))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Details in an entry's menu

    /// <summary>A registry with the English and the German base texts, to resolve the menu entry's label and tooltip.</summary>
    /// <returns>The registry.</returns>
    private static TextRegistry _Texts()
    {
        TextRegistry texts = new();
        texts.Add<BaseTexts>(new(), "base");
        texts.AddTranslation<BaseTexts>("de", new BaseTextsGerman(), "base");
        return texts;
    }

    [Test]
    public async Task TheMenuEntryIsAnEnabledLocalDetailsWithItsTooltip()
    {
        TextRegistry texts = _Texts();

        ContextMenuEntry entry = DetailsPageRules.DetailsMenuEntry(static () => ValueTask.CompletedTask);

        await Assert.That(entry.Label.Resolve(texts, "en")).IsEqualTo("Details");
        await Assert.That(entry.Tooltip?.Resolve(texts, "en")).IsEqualTo("Show the details of this entry");
        await Assert.That(entry.DisabledReason is null).IsTrue();
        await Assert.That(entry.CommandName).IsNull();
        await Assert.That(entry.Children is null).IsTrue();
        await Assert.That(entry.IsHeader).IsFalse();
    }

    [Test]
    public async Task TheMenuEntryRunsTheOpenItWasGiven()
    {
        int runs = 0;
        ContextMenuEntry entry = DetailsPageRules.DetailsMenuEntry(() =>
        {
            runs++;
            return ValueTask.CompletedTask;
        });

        await entry.Local!(); // Non-null: the entry is a local action.

        await Assert.That(runs).IsEqualTo(1);
    }

    [Test]
    public async Task GermanMenuEntrySpeaksOfEinzelheiten()
    {
        TextRegistry texts = _Texts();

        ContextMenuEntry entry = DetailsPageRules.DetailsMenuEntry(static () => ValueTask.CompletedTask);

        await Assert.That(entry.Label.Resolve(texts, "de")).IsEqualTo("Einzelheiten");
        await Assert.That(entry.Tooltip?.Resolve(texts, "de")).IsEqualTo("Einzelheiten dieses Eintrags zeigen");
    }

    [Test]
    public async Task MenuEntryRefusesAMissingOpen() =>
        await Assert.That(() => DetailsPageRules.DetailsMenuEntry(null!)).Throws<ArgumentNullException>();

    #endregion

    #region Gone after a dropped selection

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WithoutASelectedEntryTheMarkStaysAsItWas(bool gone)
    {
        int reads = 0;

        bool after = DetailsPageRules.GoneAfterDrop<string>(gone, null, entry =>
        {
            reads++;
            return entry;
        });

        await Assert.That(after).IsEqualTo(gone);
        await Assert.That(reads).IsEqualTo(0);
    }

    [Test]
    public async Task ASelectedEntryThatLeftTheRowsIsGone() =>
        await Assert.That(DetailsPageRules.GoneAfterDrop(false, "seven", static _ => null)).IsTrue();

    [Test]
    public async Task ASelectedEntryThatIsStillThereIsNotGone() =>
        await Assert.That(DetailsPageRules.GoneAfterDrop(true, "seven", static entry => entry)).IsFalse();

    [Test]
    public async Task MissingRereadIsRefused() =>
        await Assert.That(() => DetailsPageRules.GoneAfterDrop(false, "seven", null!)).Throws<ArgumentNullException>();

    #endregion
}
