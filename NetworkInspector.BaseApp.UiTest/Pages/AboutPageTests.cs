// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>About keeps private facts out of the copied program information, and no page, About included, opens before
/// the licenses
/// are accepted.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge; settings and plugin copies in
/// folders of the test
/// run); Copy info writes the in-page clipboard stand-in (<see cref="PageClipboard"/>), never the person's clipboard.
/// Sync: the hooks of
/// Components/Pages/AboutPage.razor (about-rows, copy-preview, copy-program-info, about-license, the part id licenses),
/// the test plugin
/// PathReasonPlugin of samples/Sample.Application.TestPlugins.PluginsPage (its UI name and the words
/// <see cref="_Reason"/>).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class AboutPageTests : JourneyTest
{
    /// <summary>The UI name of the test plugin whose start fails with a reason that names its own file path.</summary>
    private const string _PathPlugin = "Path Reason Plugin";

    /// <summary>The words of that plugin's reason before the path.</summary>
    private const string _Reason = "cannot open ";

    /// <summary>The file of that plugin inside its copied folder.</summary>
    private const string _PathPluginFile = "Sample.Application.TestPlugins.PluginsPage.dll";

    /// <summary>Replaces the browser clipboard with the in-page stand-in before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    [Test, Property("Card", "TEST-PAGE-ABOUT-PRIVATE")]
    public async Task CopyHoldsThePluginReasonWithoutPathsTokensOrNames()
    {
        // The token on, a settings folder named after the user, and a test plugin whose start fails naming its full
        // file path.
        string settings = TestRunTemp.CreateFolder("ni-about-" + Environment.UserName + "-").FullName;
        TestPluginCopy plugins = UiSample.CopyTestPlugins("PluginsPage");
        string pluginFolder = plugins.Folders["PluginsPage"];
        string pluginPath = Path.Combine(pluginFolder, _PathPluginFile);
        try
        {
            await using UiSample sample = await UiSample.StartInAsync(settings, "--set", "access.requireToken=true", "--set", plugins.Set);
            await sample.AcceptLicensesAsync();
            await Shells.WaitSettledAsync(sample);
            string token = sample.Token!; // the token is on: the run printed it
            string startKey = sample.Address.Query.TrimStart('?').Split('=')[^1];
            await _ThrowUnlessPathReasonAsync(sample, pluginPath);
            await Page.SetViewportSizeAsync(1280, 900);
            await OpenInteractiveAsync(Page, sample.Address.AbsoluteUri);
            await Shells.OpenFromRailAsync(Page, "about");

            await PageClipboard.WriteAsync(Page, string.Empty);
            await Page.Locator("[data-test=about-page] [data-test=copy-program-info]").ClickAsync();
            string copied = await PageClipboard.WaitForTextAsync(Page);
            string[] lines = copied.Split('\n');
            string? pluginLine = lines.FirstOrDefault(static line => line.Contains(_PathPlugin, StringComparison
                .Ordinal));

            // The plugin's line with its state and its reason, and no private fact anywhere in the text.
            await Assert.That(pluginLine).IsNotNull().Because(copied);
            await Assert.That(pluginLine!).Contains("failed"); // the assertion above stopped the test on null
            await Assert.That(copied).Contains(_Reason.Trim());
            await Assert.That(copied).DoesNotContain(pluginPath);
            await Assert.That(copied).DoesNotContain(pluginFolder);
            await Assert.That(copied).DoesNotContain(Path.GetFileName(pluginFolder));
            await Assert.That(copied).DoesNotContain(TestRunTemp.Root);
            await Assert.That(copied).DoesNotContain(settings);
            await Assert.That(copied).DoesNotContain(Path.GetFileName(settings));
            await Assert.That(copied).DoesNotContain(token);
            await Assert.That(copied).DoesNotContain(startKey);
            await Assert.That(copied).DoesNotContain(Environment.UserName);
            await Assert.That(copied).DoesNotContain(Environment.MachineName);
            await Assert.That(Regex.IsMatch(copied, @"[A-Za-z]:[\\/]|(^|\s)/(home|Users|tmp|var)/")).IsFalse().Because(copied);
        }
        finally
        {
            try
            {
                Directory.Delete(settings, recursive: true);
            }
            catch (IOException)
            {
                // A file still held by an ending writer: the folder stays in the test run's temporary folder, which the
                // run removes.
            }
        }
    }

    /// <summary>Throws unless <c>plugins.list</c> shows the path test plugin failed with a reason that names its full
    /// file path: the
    /// seed of the privacy test, so a missing seed fails as setup and not as a passed privacy check.</summary>
    /// <param name="sample">The sample, plugins settled.</param>
    /// <param name="pluginPath">The full path of the plugin's file.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The plugin is missing, did not fail, or its reason names no
    /// path.</exception>
    private static async Task _ThrowUnlessPathReasonAsync(UiSample sample, string pluginPath)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}"));
        JsonElement[] rows = [.. list.RootElement.GetProperty("entries").EnumerateArray()
            .Where(static row => row.GetProperty("name").GetString() == "testplugins.pluginspage.pathreason")];
        string state = rows.Length == 1
            ? rows[0].GetProperty("state").GetString() ?? string.Empty
            : Invariant($"{rows.Length} rows");
        string reason = rows.Length == 1
            ? rows[0].GetProperty("reason").GetString() ?? string.Empty
            : string.Empty;
        if (state != "failed" || !reason.Contains(_Reason + pluginPath, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(Invariant($"The path test plugin is not as the seed needs: {state} {reason}"));
        }
    }

    [Test, Property("Card", "TEST-PAGE-ABOUT-BEFORE-ACCEPT")]
    public async Task NoPageOpensBeforeAcceptance()
    {
        await using UiSample sample = await UiSample.StartAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        ILocator popup = Page.Locator("[data-test=license-popup]");
        ILocator about = Page.Locator("[data-test=about-page]");

        // The address of About: the popup above everything, no page.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "about").AbsoluteUri);
        await Assertions.Expect(popup).ToBeVisibleAsync();
        int pagesAtAddress = await Shells.Host(Page).CountAsync();
        int aboutAtAddress = await about.CountAsync();

        // About and Settings in the rail: the rail lies under the popup's layer, so each click is forced past the
        // actionability check
        // and lands where the entry is; the popup stays, no page.
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(popup).ToBeVisibleAsync();
        await Shells.Entry(Page, "about").ClickAsync(new() { Force = true });
        await Shells.Entry(Page, "settings").ClickAsync(new() { Force = true });
        await Assertions.Expect(popup).ToBeVisibleAsync();
        int pagesAfterClicks = await Shells.Host(Page).CountAsync();
        int aboutAfterClicks = await about.CountAsync();

        // After Accept the same click opens About.
        await Page.Locator("[data-test=license-accept]").ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        await Shells.OpenFromRailAsync(Page, "about");

        await Assert.That(pagesAtAddress).IsEqualTo(0).Because("the address of About opens no page before acceptance");
        await Assert.That(aboutAtAddress).IsEqualTo(0);
        await Assert.That(pagesAfterClicks).IsEqualTo(0).Because("the rail opens no page before acceptance");
        await Assert.That(aboutAfterClicks).IsEqualTo(0);
    }
}
