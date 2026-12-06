// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The declared tools of a top row fold by their priority into one More menu that lists them with icon and
/// name.</summary>
/// <remarks>
/// Sync: the class names and data-* hooks of NetworkInspector.BaseApp/Components/Shared/ToolRow.razor (.ni-tool-row,
/// data-tool, data-test=tools-more, data-test=tool-menu) and the Gallery's top row tools of
/// samples/Sample.Application/Pages/GalleryPage.razor.cs
/// (ids and priorities 6 to 1, the commands they run).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ToolFoldTests : JourneyTest
{
    /// <summary>The Gallery's top row tools from priority 6 down to 1 (declared in this order).</summary>
    private static readonly string[] _ByPriority = ["gallery-add", "gallery-info", "gallery-warning", "gallery-error", "gallery-count", "gallery-reset"];

    /// <summary>The selector of the tool buttons of a tool row.</summary>
    private const string _RowTools = ".ni-tool-row > [data-tool]:visible";

    [Test, Property("Card", "TEST-UI-TOOL-FOLD")]
    public async Task GalleryToolsFoldByPriorityIntoAMoreMenuWithIconAndName()
    {
        // A fresh counter at 0 after the sample plugin's start raised it, so Reset starts disabled with its reason.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator top = Page.Locator("[data-test=top-row]");
        ILocator more = top.Locator("[data-test=tools-more]");

        // At 1920 px all six show in the row and the More button is gone.
        await Assertions.Expect(top.Locator(_RowTools)).ToHaveCountAsync(6);
        await Assertions.Expect(more).ToBeHiddenAsync();
        IReadOnlyList<string> wide = await _IdsAsync(top.Locator(_RowTools));

        // At 390 px the two of highest priority stay and the More button holds the other four.
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(more).ToBeVisibleAsync();
        await Assertions.Expect(top.Locator(_RowTools)).ToHaveCountAsync(2);
        IReadOnlyList<string> narrow = await _IdsAsync(top.Locator(_RowTools));
        await ShotAsync(Page, "tools-390-gallery");

        // The two inline tools run their commands: Add one makes Reset enabled.
        await top.Locator("[data-tool=gallery-add]").ClickAsync();
        await top.Locator("[data-tool=gallery-info]").ClickAsync();
        ILocator menu = Page.Locator("[data-test=tool-menu]");
        await more.ClickAsync();
        ILocator entries = menu.Locator("[role=menuitem]");
        await Assertions.Expect(entries).ToHaveCountAsync(4);
        await Assertions.Expect(menu.Locator("[data-tool=gallery-reset]")).Not.ToHaveAttributeAsync("aria-disabled", "true");
        IReadOnlyList<string> folded = await _IdsAsync(entries);
        IReadOnlyList<string> names = [.. (await entries.Locator(".ni-context-label").AllInnerTextsAsync()).Select(static text => text
            .Trim())];
        int icons = await entries.Locator("svg.ni-icon").CountAsync();
        await ShotAsync(Page, "tools-390-gallery-more");

        // Each folded tool runs from the menu, and the menu closes after each.
        foreach (string id in folded)
        {
            if (await menu.CountAsync() == 0)
            {
                await more.ClickAsync();
            }

            await menu.Locator(Invariant($"[data-tool={id}]")).ClickAsync();
            await Assertions.Expect(menu).ToHaveCountAsync(0);
        }

        // Reset set the counter to 0: in the menu it is disabled, its tooltip gives the reason, and a click runs
        // nothing.
        await more.ClickAsync();
        ILocator reset = menu.Locator("[data-tool=gallery-reset]");
        await Assertions.Expect(reset).ToHaveAttributeAsync("aria-disabled", "true");
        await reset.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync("Already 0");
        await reset.ClickAsync(new() { Force =
            true }); // Force: Playwright refuses to click an element with aria-disabled.

        // A last Add one after the disabled Reset: once it is in the log, a Reset the click had run would be there too.
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        await top.Locator("[data-tool=gallery-add]").ClickAsync();
        IReadOnlyList<string> ran = await _UiCommandsAsync(sample, 7);

        // At 320 px nothing scrolls sideways.
        await Page.SetViewportSizeAsync(320, 568);
        await Assertions.Expect(top.Locator(_RowTools)).Not.ToHaveCountAsync(0);
        bool fits = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"
            + " && [...document.querySelectorAll('[data-test=top-row], [data-test=page-top], .ni-tool-row')].every(n => n.scrollWidth <= n.clientWidth)");

        await Assert.That(wide).IsEquivalentTo(_ByPriority, CollectionOrdering.Matching);
        await Assert.That(narrow).IsEquivalentTo(_ByPriority[..2], CollectionOrdering.Matching);
        await Assert.That(folded).IsEquivalentTo(_ByPriority[2..], CollectionOrdering.Matching);
        await Assert.That(names).IsEquivalentTo(["Warning message", "Error message", "Count to 10", "Reset counter"], CollectionOrdering.Matching);
        await Assert.That(icons).IsEqualTo(4);
        await Assert.That(ran).IsEquivalentTo(["sample.counter.add", "sample.messages.emit", "sample.messages.emit", "sample.messages.emit",
            "sample.job.count", "sample.counter.reset", "sample.counter.add"], CollectionOrdering.Any).Because(string.Join(", ", ran));
        await Assert.That(fits).IsTrue();
    }

    /// <summary>The tool ids of the located elements, in document order.</summary>
    /// <param name="tools">The tools.</param>
    /// <returns>The ids.</returns>
    private static async Task<IReadOnlyList<string>> _IdsAsync(ILocator tools) =>
        await tools.EvaluateAllAsync<string[]>("nodes => nodes.map(n => n.getAttribute('data-tool'))");

    /// <summary>The names of the sample's commands with origin ui in the command log (the shell's own, such as
    /// ui.navigate, left
    /// out), once at least <paramref name="atLeast"/> of them ran or after 20 s (a command runs after its click
    /// returned).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="atLeast">The count to wait for.</param>
    /// <returns>The names.</returns>
    /// <remarks>Polls the command log: REST offers no change event.</remarks>
    private static async Task<IReadOnlyList<string>> _UiCommandsAsync(UiSample sample, int atLeast)
    {
        Stopwatch watch = Stopwatch.StartNew();
        string[] names = [];
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
            names = [.. log.RootElement.GetProperty("entries").EnumerateArray()
                .Where(static entry => entry.GetProperty("origin").GetString() == "ui")
                .Select(static entry => entry.GetProperty("name").GetString()!)
                .Where(static name => name.StartsWith("sample.", StringComparison.Ordinal))];
            if (names.Length >= atLeast)
            {
                return names;
            }

            // A bounded wait for the commands of the clicks: REST offers no change event.
            await Task.Delay(50);
        }

        return names;
    }
}
