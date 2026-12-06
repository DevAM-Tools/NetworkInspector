// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The details share of a page: its bounds, the stored value with its default, and the change of the part.
/// In-process
/// only (Contained).</summary>
public sealed class DetailsSharesTests
{
    #region Helpers

    /// <summary>Runs an action as if inside a changing command handler (the async-local scope of the
    /// pipeline).</summary>
    /// <param name="action">The action.</param>
    private static void _InHandler(Action action)
    {
        CommandScope? before = CommandScope.Current.Value;
        CommandScope.Current.Value = new CommandScope("app", "ui.details.resize", CommandKind.Change, null, CommandOrigin.Ui);
        try
        {
            action();
        }
        finally
        {
            CommandScope.Current.Value = before;
        }
    }

    #endregion

    #region Rules

    [Test]
    [Arguments(0.15, true)]
    [Arguments(0.85, true)]
    [Arguments(0.4, true)]
    [Arguments(0.1499, false)]
    [Arguments(0.8501, false)]
    [Arguments(double.NaN, false)]
    [Arguments(double.PositiveInfinity, false)]
    [Arguments(double.NegativeInfinity, false)]
    public async Task IsValidAcceptsOnlyFiniteSharesFromMinToMax(double share, bool expected)
    {
        bool valid = DetailsShareRules.IsValid(share);

        await Assert.That(valid).IsEqualTo(expected);
    }

    [Test]
    public async Task RangeTextNamesTheBoundsOfTheRules()
    {
        string text = DetailsShareRules.RangeText;

        await Assert.That(text).IsEqualTo("a number from 0.15 to 0.85");
    }

    #endregion

    #region Stored share

    [Test]
    public async Task ShareOfAPageWithoutAnEntryIsTheDefault()
    {
        double share = DetailsShares.Empty.ShareOf("messages");

        await Assert.That(share).IsEqualTo(0.5);
        await Assert.That(DetailsShares.Empty.ByPage.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ShareOfAPageWithAValidEntryIsTheStoredShare()
    {
        DetailsShares shares = new(new Dictionary<string, double>(StringComparer.Ordinal) { ["messages"] = 0.6, ["jobs"] = 0.2 });

        await Assert.That(shares.ShareOf("messages")).IsEqualTo(0.6);
        await Assert.That(shares.ShareOf("jobs")).IsEqualTo(0.2);
        await Assert.That(shares.ShareOf("Messages")).IsEqualTo(0.5);
    }

    [Test]
    public async Task ShareOfAPageWithAnInvalidEntryIsTheDefault()
    {
        DetailsShares shares = new(new Dictionary<string, double>(StringComparer.Ordinal) { ["messages"] = 2.0, ["jobs"] = double
            .NaN });

        await Assert.That(shares.ShareOf("messages")).IsEqualTo(0.5);
        await Assert.That(shares.ShareOf("jobs")).IsEqualTo(0.5);
    }

    [Test]
    public async Task ShareOfANullPageThrows()
    {
        await Assert.That(() => DetailsShares.Empty.ShareOf(null!))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard.
    }

    [Test]
    public async Task ANullDictionaryThrows()
    {
        await Assert.That(() => new DetailsShares(null!))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard.
    }

    #endregion

    #region Change of the part

    [Test]
    public async Task StateAddsThePartWithEmptyShares()
    {
        UiStateStore store = new(TimeProvider.System);

        DetailsSharesState state = new(store);

        await Assert.That(state.Part.Name).IsEqualTo("ui.detailsShares");
        await Assert.That(state.Part.Value).IsSameReferenceAs(DetailsShares.Empty);
    }

    [Test]
    public async Task StateAfterTheStoreFrozeThrows()
    {
        UiStateStore store = new(TimeProvider.System);
        store.Freeze();

        await Assert.That(() => new DetailsSharesState(store)).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task SetKeepsOtherPagesReplacesTheSamePageAndSchedulesASaveEachTime()
    {
        UiStateStore store = new(TimeProvider.System);
        DetailsSharesState state = new(store);
        int saves = 0;
        state.ScheduleSave = () => saves++;
        long version = state.Part.Version;

        _InHandler(() =>
        {
            state.Set(store, "messages", 0.5);
            state.Set(store, "jobs", 0.3);
            state.Set(store, "messages", 0.7);
        });

        await Assert.That(saves).IsEqualTo(3);
        await Assert.That(state.Part.Version).IsEqualTo(version + 3);
        await Assert.That(state.Part.Value.ByPage.Count).IsEqualTo(2);
        await Assert.That(state.Part.Value.ShareOf("messages")).IsEqualTo(0.7);
        await Assert.That(state.Part.Value.ShareOf("jobs")).IsEqualTo(0.3);
    }

    [Test]
    public async Task SetOutsideACommandHandlerThrowsAndSchedulesNoSave()
    {
        UiStateStore store = new(TimeProvider.System);
        DetailsSharesState state = new(store);
        int saves = 0;
        state.ScheduleSave = () => saves++;

        await Assert.That(() => state.Set(store, "messages", 0.5)).Throws<InvalidOperationException>();
        await Assert.That(saves).IsEqualTo(0);
        await Assert.That(state.Part.Value).IsSameReferenceAs(DetailsShares.Empty);
    }

    [Test]
    public async Task SetWithANullPageThrows()
    {
        UiStateStore store = new(TimeProvider.System);
        DetailsSharesState state = new(store);

        await Assert.That(() => _InHandler(() => state.Set(store, null!, 0.5)))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard.
    }

    #endregion
}
