// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What a popup layer shows of the shared stack: the page layer and the window layer, the shown page, a gate,
/// an empty stack.</summary>
public sealed class PopupLayerArrangeTests
{
    /// <summary>An open popup of a page, or a gate when <paramref name="page"/> is null.</summary>
    /// <param name="id">The id.</param>
    /// <param name="page">The page, or null.</param>
    /// <returns>The entry.</returns>
    private static OpenPopup _Popup(long id, string? page) => new(new PopupId(id), "sample.rename", "{}", null, page);

    [Test]
    public async Task NeitherLayerTakesAWidgetPopup()
    {
        OpenPopup[] stack = [_Popup(1, "dashboard"), new(new PopupId(2), "sample.widgetRename", "{}", "1", "dashboard")];

        PopupLayerView page = PopupLayer.Arrange(stack, PopupLayerKind.Page, "dashboard");
        PopupLayerView window = PopupLayer.Arrange(stack, PopupLayerKind.Window, null);

        await Assert.That(page.Entries.Select(static popup => popup.Id.Value)).IsEquivalentTo([1L]);
        await Assert.That(page.TopIndex).IsEqualTo(0);
        await Assert.That(window.Entries).IsEmpty();
    }

    [Test]
    public async Task EmptyStackShowsNothing()
    {
        PopupLayerView page = PopupLayer.Arrange([], PopupLayerKind.Page, "counter");
        PopupLayerView window = PopupLayer.Arrange([], PopupLayerKind.Window, null);

        await Assert.That(page).IsSameReferenceAs(PopupLayerView.Empty);
        await Assert.That(window.ShownCount).IsEqualTo(0);
        await Assert.That(window.TopIndex).IsEqualTo(-1);
    }

    [Test]
    public async Task PageLayerRendersEveryPageEntryAndShowsTheShownPagesTopLast()
    {
        OpenPopup[] stack = [_Popup(1, "counter"), _Popup(2, "messages"), _Popup(3, "counter"), _Popup(4, "messages")];

        PopupLayerView view = PopupLayer.Arrange(stack, PopupLayerKind.Page, "counter");

        await Assert.That(view.Entries.Select(static popup => popup.Id.Value)).IsEquivalentTo([1L, 2L, 3L, 4L],
            CollectionOrdering.Matching);
        await Assert.That(view.Shown).IsEquivalentTo([true, false, true, false], CollectionOrdering.Matching);
        await Assert.That(view.TopIndex).IsEqualTo(2);
        await Assert.That(view.ShownCount).IsEqualTo(2);
    }

    [Test]
    public async Task PageLayerOfAPageWithoutPopupsIsHidden()
    {
        OpenPopup[] stack = [_Popup(1, "counter")];

        PopupLayerView other = PopupLayer.Arrange(stack, PopupLayerKind.Page, "messages");
        PopupLayerView none = PopupLayer.Arrange(stack, PopupLayerKind.Page, null);

        await Assert.That(other.ShownCount).IsEqualTo(0);
        await Assert.That(other.TopIndex).IsEqualTo(-1);
        await Assert.That(other.Entries.Count).IsEqualTo(1);
        await Assert.That(none.ShownCount).IsEqualTo(0);
    }

    [Test]
    public async Task WindowLayerTakesTheGatesOnlyAllShown()
    {
        OpenPopup[] stack = [_Popup(1, "counter"), _Popup(2, null), _Popup(3, "counter"), _Popup(4, null)];

        PopupLayerView view = PopupLayer.Arrange(stack, PopupLayerKind.Window, "counter");

        await Assert.That(view.Entries.Select(static popup => popup.Id.Value)).IsEquivalentTo([2L, 4L],
            CollectionOrdering.Matching);
        await Assert.That(view.Shown).IsEquivalentTo([true, true], CollectionOrdering.Matching);
        await Assert.That(view.TopIndex).IsEqualTo(1);
    }

    [Test]
    public async Task AGateMakesNoPagePopupOperable()
    {
        OpenPopup[] stack = [_Popup(1, "counter"), _Popup(2, null)];

        PopupLayerView view = PopupLayer.Arrange(stack, PopupLayerKind.Page, "counter");

        await Assert.That(view.ShownCount).IsEqualTo(1);
        await Assert.That(view.TopIndex).IsEqualTo(-1);
    }

    [Test]
    public async Task NullStackThrows() =>
        await Assert.That(() => PopupLayer.Arrange(null!, PopupLayerKind.Page, "counter")).Throws<ArgumentNullException>();
}

/// <summary>The trail text of a page's stack: one, two, four, and five names.</summary>
public sealed class PopupTrailTests
{
    [Test]
    [Arguments(new[] { "A" }, "A")]
    [Arguments(new[] { "New counter", "Discard changes?" }, "New counter › Discard changes?")]
    [Arguments(new[] { "A", "B", "C", "D" }, "A › B › C › D")]
    [Arguments(new[] { "A", "B", "C", "D", "E" }, "… › C › D › E")]
    public async Task AtMostFourNamesElseTheLastThree(string[] titles, string text)
    {
        (string shown, string tip) = PopupTrail.Format(titles);

        await Assert.That(shown).IsEqualTo(text);
        await Assert.That(tip).IsEqualTo(string.Join(" › ", titles));
    }

    [Test]
    public async Task NullTitlesThrow() => await Assert.That(() => PopupTrail.Format(null!))
        .Throws<ArgumentNullException>();
}

/// <summary>The title of an open popup: the own title of a confirm and of the close question (read or from its JSON), a
/// file
/// browser's for its setting (read or from its JSON), the type's, and the id of an unknown type.</summary>
[Category("Slow")] // Slow by design: composes the sample in process.
public sealed class PopupTitlesTests
{
    [Test]
    public async Task ConfirmOwnTitleTypeTitleAndUnknownType()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        CoreComposition core = sample.Composition;
        ConfirmParameters ask = new("Discard changes?", "Lost.", "Discard", "Keep", Destructive: true);
        OpenPopup confirm = new(new PopupId(1), BasePopups.Confirm.Id, JsonSerializer.Serialize(ask, BaseJson.Options),
            null, "counter");
        OpenPopup broken = confirm with { ParametersJson = "{" };
        OpenPopup rename = new(new PopupId(2), "sample.rename", "{\"name\":\"A\"}", null, "counter");
        OpenPopup unknown = new(new PopupId(3), "sample.gone", "{}", null, "counter");

        await Assert.That(PopupTitles.Of(confirm, null, core, "en")).IsEqualTo("Discard changes?");
        await Assert.That(PopupTitles.Of(confirm, ask with { Title = "Read" }, core, "en")).IsEqualTo("Read");
        await Assert.That(PopupTitles.Of(broken, null, core, "en")).IsEqualTo("Confirm");
        await Assert.That(PopupTitles.Of(rename, null, core, "en")).IsEqualTo("Rename");
        await Assert.That(PopupTitles.Of(unknown, null, core, "en")).IsEqualTo("sample.gone");
    }

    [Test]
    public async Task FileBrowserForASettingNamesItReadOrFromItsJson()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        CoreComposition core = sample.Composition;
        FileBrowserParameters forPaths = new(FileBrowserMode.Folder, ForSetting: "plugins.paths");
        OpenPopup browser = new(new PopupId(4), BasePopups.FileBrowser.Id, JsonSerializer.Serialize(forPaths, BaseJson
            .Options), null, "settings");
        OpenPopup plain = browser with { ParametersJson = JsonSerializer.Serialize(new FileBrowserParameters(
            FileBrowserMode.Open), BaseJson.Options) };
        OpenPopup broken = browser with { ParametersJson = "{" };

        await Assert.That(PopupTitles.Of(browser, forPaths, core, "en")).IsEqualTo("Choose a folder for plugins.paths");
        await Assert.That(PopupTitles.Of(browser, null, core, "en")).IsEqualTo("Choose a folder for plugins.paths");
        await Assert.That(PopupTitles.Of(browser, null, core, "de")).IsEqualTo("Ordner für plugins.paths wählen");
        await Assert.That(PopupTitles.Of(plain, null, core, "en")).IsEqualTo("Choose a file");
        await Assert.That(PopupTitles.Of(plain, new FileBrowserParameters(FileBrowserMode.Open), core, "en")).IsEqualTo(
            "Choose a file");
        await Assert.That(PopupTitles.Of(broken, null, core, "en")).IsEqualTo("Choose a file");
    }

    [Test]
    public async Task CloseQuestionOwnTitleReadOrFromItsJsonElseTheTypeTitle()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        CoreComposition core = sample.Composition;
        CloseQuestionParameters ask = new("Close Sample Application?", [], [], ["The open page"]);
        OpenPopup close = new(new PopupId(5), BasePopups.CloseQuestion.Id, JsonSerializer.Serialize(ask, BaseJson
            .Options), null, null);
        OpenPopup broken = close with { ParametersJson = "{" };

        await Assert.That(PopupTitles.Of(close, null, core, "en")).IsEqualTo("Close Sample Application?");
        await Assert.That(PopupTitles.Of(close, ask with { Title = "Read" }, core, "en")).IsEqualTo("Read");
        await Assert.That(PopupTitles.Of(broken, null, core, "en")).IsEqualTo("Close the application");
        await Assert.That(PopupTitles.Of(broken, null, core, "de")).IsEqualTo("Anwendung schließen");
    }
}
