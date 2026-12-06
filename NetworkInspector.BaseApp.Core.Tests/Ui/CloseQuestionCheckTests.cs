// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The parameters check of the close question (<see cref="BasePopups.CheckCloseQuestion"/>): what the view can
/// show passes,
/// a missing title, list, or entry and a count below 1 are refused naming the member; the close question asked with
/// such parameters
/// is refused before it reaches the stack.</summary>
public sealed class CloseQuestionCheckTests
{
    #region Parameters

    /// <summary>A section the view can show.</summary>
    private static readonly CloseQuestionSection _Jobs = new("jobs", 1, "1 running job", "Cancelled when the application closes.", ["Count to 0"]);

    /// <summary>A lost entry the view can show.</summary>
    private static readonly CloseQuestionLost _Profile = new("profile", "Profile", 2, "ui.theme");

    /// <summary>A question the view can show: one section, one lost entry, one saved entry.</summary>
    private static readonly CloseQuestionParameters _Valid = new("Close Sample?", [_Jobs], [_Profile], ["The open page"]);

    #endregion

    [Test]
    public async Task ShowableQuestionPasses()
    {
        CommandError? withAll = BasePopups.CheckCloseQuestion(_Valid);
        CommandError? empty = BasePopups.CheckCloseQuestion(new CloseQuestionParameters("Close Sample?", [], [], []));

        await Assert.That(withAll).IsNull();
        await Assert.That(empty).IsNull();
    }

    [Test]
    public async Task EmptyTitleIsRefused()
    {
        CommandError? refused = BasePopups.CheckCloseQuestion(_Valid with { Title = string.Empty });

        await Assert.That(refused?.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused?.Parameter).IsEqualTo("title");
        await Assert.That(refused?.Message).IsEqualTo("The close question needs a title.");
    }

    [Test]
    public async Task SectionWithoutWhatTheViewNeedsIsRefused()
    {
        CloseQuestionSection noItem = _Jobs with { Items = ["a", null!] }; // Null: the case under test.
        CommandError? zero = BasePopups.CheckCloseQuestion(_Valid with { Sections = [_Jobs with { Count = 0 }] });
        CommandError? missingItem = BasePopups.CheckCloseQuestion(_Valid with { Sections = [_Jobs, noItem] });
        CommandError? missingEntry = BasePopups.CheckCloseQuestion(_Valid with { Sections = [
            null!] }); // Null: the case under test.
        CommandError? missingList = BasePopups.CheckCloseQuestion(_Valid with { Sections =
            null! }); // Null: the case under test.

        await Assert.That(zero?.Parameter).IsEqualTo("sections");
        await Assert.That(zero?.Message)
            .IsEqualTo("Each section of the close question needs a kind, a count of 1 or more, a title, a consequence, and items.");
        await Assert.That(missingItem?.Parameter).IsEqualTo("sections");
        await Assert.That(missingEntry?.Parameter).IsEqualTo("sections");
        await Assert.That(missingList?.Parameter).IsEqualTo("sections");
    }

    [Test]
    public async Task LostEntryWithoutWhatTheViewNeedsIsRefused()
    {
        CommandError? zero = BasePopups.CheckCloseQuestion(_Valid with { Lost = [_Profile with { Count = 0 }] });
        CommandError? noTab = BasePopups.CheckCloseQuestion(_Valid with { Lost = [_Profile, _Profile with { Tab = string
            .Empty }] });
        CommandError? missingList = BasePopups.CheckCloseQuestion(_Valid with { Lost =
            null! }); // Null: the case under test.
        CommandError? one = BasePopups.CheckCloseQuestion(_Valid with { Lost = [_Profile with { Count = 1 }] });

        await Assert.That(zero?.Parameter).IsEqualTo("lost");
        await Assert.That(zero?.Message)
            .IsEqualTo("Each lost entry of the close question needs a tab, its name, a count of 1 or more, and a first key.");
        await Assert.That(noTab?.Parameter).IsEqualTo("lost");
        await Assert.That(missingList?.Parameter).IsEqualTo("lost");
        await Assert.That(one).IsNull();
    }

    [Test]
    public async Task SavedListWithoutItsEntriesIsRefused()
    {
        CommandError? missingEntry = BasePopups.CheckCloseQuestion(_Valid with { Saved = ["The open page",
            null!] }); // Null: the case under test.
        CommandError? missingList = BasePopups.CheckCloseQuestion(_Valid with { Saved =
            null! }); // Null: the case under test.

        await Assert.That(missingEntry?.Parameter).IsEqualTo("saved");
        await Assert.That(missingEntry?.Message).IsEqualTo("The saved list of the close question needs its entries.");
        await Assert.That(missingList?.Parameter).IsEqualTo("saved");
    }

    [Test]
    public async Task NullParametersThrow()
    {
        await Assert.That(() => BasePopups.CheckCloseQuestion(null!))
            .Throws<ArgumentNullException>(); // Null: the case under test.
    }

    [Test]
    [Category("Slow")] // Slow by design: composes the whole core.
    public async Task RefusedQuestionNeverReachesTheStack()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        bool asked = core.Popups.TryAskToClose(_Valid with { Sections = [_Jobs with { Count = 0 }] },
            out PopupHandle<CloseQuestionResult>? question,
            out CommandError? refused);

        await Assert.That(asked).IsFalse();
        await Assert.That(question).IsNull();
        await Assert.That(refused?.Parameter).IsEqualTo("sections");
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }
}
