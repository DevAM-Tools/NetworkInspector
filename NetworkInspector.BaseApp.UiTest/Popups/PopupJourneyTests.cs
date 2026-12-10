// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Popups;

/// <summary>An agent opens, reads, and answers a typed popup the window shows.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PopupTypedTests : JourneyTest
{
    [Test, Property("Card", "TEST-POPUP-TYPED")]
    public async Task AgentOpensReadsAndAnswersRename()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        using JsonDocument first = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"}}"));
        long id = first.RootElement.GetProperty("id").GetInt64();
        await Assertions.Expect(Page.Locator("[data-test=rename-name]")).ToHaveValueAsync("Alpha");
        string state = await Shells.RunAsync(sample, "ui.state");
        _ = await Shells.RunAsync(sample, "ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"Rename\",\"values\":{{\"name\":\"Beta\"}}}}"));
        await Assertions.Expect(Page.Locator("[data-test=popup-layer] .ni-popup")).ToHaveCountAsync(0);
        await Assertions.Expect(Page.Locator("[data-test=sample-title]")).ToHaveTextAsync("Beta");
        using JsonDocument second = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Beta\"}}"));

        await Assert.That(Regex.IsMatch(state, "\"id\":(\\{\"value\":)?" + id.ToString(CultureInfo.InvariantCulture) + "\\b")).IsTrue().Because(
            state);
        await Assert.That(state).Contains("\"typeId\":\"sample.rename\"");
        await Assert.That(state).Contains("Alpha");
        await Assert.That(second.RootElement.GetProperty("id").GetInt64()).IsGreaterThan(id);
    }
}

/// <summary>A confirm over a form: the form stays visible behind it with a trail; Escape closes only the confirm, focus
/// returns,
/// both windows follow, work goes on.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a running job.
public sealed class PopupStackTests : JourneyTest
{
    /// <summary>The longest wait for the job to count once more (it counts every 100 ms).</summary>
    private static readonly TimeSpan _ProgressWait = TimeSpan.FromSeconds(15);

    [Test, Property("Card", "TEST-POPUP-STACK")]
    public async Task EscapeClosesOnlyConfirmFocusReturnsWorkContinues()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        string dashboard = new Uri(sample.Root, "dashboard").AbsoluteUri;
        await OpenInteractiveAsync(Page, dashboard);
        IPage other = await OpenWindowAsync(dashboard);
        await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
        using JsonDocument job = JsonDocument.Parse(await Shells.RunAsync(sample, "sample.job.count", "{\"to\":100,\"stepMilliseconds\":100}"));
        long jobId = job.RootElement.GetProperty("jobId").GetInt64();

        // The windows show the dashboard; the form opens from the app menu (Sample ▸ New counter).
        await Shells.PickAppMenuAsync(Page, "app/sample", "app/sample/new counter");
        ILocator form = Page.Locator("[data-popup-type='sample.counter.new']");
        await form.Locator("[data-setting='sample.counter.name'] input").FillAsync("Delta");
        await form.Locator("[data-setting='sample.counter.name'] input").PressAsync("Tab");
        await form.Locator("[data-test=form-cancel]").ClickAsync();
        ILocator confirm = Page.Locator("[data-popup-type='base.confirm']");
        await Assertions.Expect(confirm).ToBeVisibleAsync();

        // Both open: the form is visible and inert behind the confirm, the trail names both, the job counts, an agent
        // is answered.
        long progressBefore = await _ProgressAsync(sample, jobId);
        bool formVisible = await form.IsVisibleAsync();
        bool formInertBehind = await form.EvaluateAsync<bool>("e => e.inert");
        await Assertions.Expect(confirm.Locator("[data-test=popup-trail]")).ToBeVisibleAsync();
        string trail = await confirm.Locator("[data-test=popup-trail]").InnerTextAsync();
        string status = await Shells.RunAsync(sample, "app.status");
        long progressWhileBoth = await _ProgressAboveAsync(sample, jobId, progressBefore);
        await Assertions.Expect(confirm).ToBeVisibleAsync();
        await ShotAsync(Page, "popup-1280-confirm-over-form");

        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(confirm).ToHaveCountAsync(0);
        await Assertions.Expect(form.Locator("[data-test=form-cancel]")).ToBeFocusedAsync();
        await Assertions.Expect(other.Locator("[data-test=popup-layer] .ni-popup")).ToHaveCountAsync(1);
        bool inertHere = await form.EvaluateAsync<bool>("e => e.inert");
        bool inertThere = await other.Locator("[data-popup-type='sample.counter.new']").EvaluateAsync<bool>("e => e.inert");
        await Assertions.Expect(Page.Locator("[data-test=popup-layer] .ni-popup")).ToHaveCountAsync(1);

        await Assert.That(formVisible).IsTrue();
        await Assert.That(formInertBehind).IsTrue();
        await Assert.That(trail).IsEqualTo("New counter › Discard changes?");
        await Assert.That(status).Contains("\"name\":\"Sample.Application\"");
        await Assert.That(progressWhileBoth).IsGreaterThan(progressBefore);
        await Assert.That(inertHere).IsFalse();
        await Assert.That(inertThere).IsFalse();
    }

    /// <summary>Waits until the job counted past a value; bounded, 15 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The job id.</param>
    /// <param name="value">The count to pass.</param>
    /// <returns>The first count above <paramref name="value"/>, or the last count read when the wait ran out.</returns>
    /// <remarks>Polls: the job's progress raises no event a test can await (the Jobs page polls it the same
    /// way).</remarks>
    private static async Task<long> _ProgressAboveAsync(UiSample sample, long id, long value)
    {
        Stopwatch watch = Stopwatch.StartNew();
        long count = await _ProgressAsync(sample, id);
        while (count <= value && watch.Elapsed < _ProgressWait)
        {
            // A bounded wait for one step of the job (100 ms per step).
            await Task.Delay(50);
            count = await _ProgressAsync(sample, id);
        }

        return count;
    }

    /// <summary>The progress count of a job (<c>jobs.read</c>).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The job id.</param>
    /// <returns>The count.</returns>
    private static async Task<long> _ProgressAsync(UiSample sample, long id)
    {
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "jobs.read", Invariant($"{{\"id\":{id}}}")));
        string text = read.RootElement.GetRawText();
        Match count = Regex.Match(text, "\"(?:count|done|current)\":(\\d+)");
        return count.Success
            ? long.Parse(count.Groups[1].Value, CultureInfo.InvariantCulture)
            : -1;
    }
}

/// <summary>The New counter form: the Settings sentence for a bad value, then the created counter.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class OptionFormTests : JourneyTest
{
    [Test, Property("Card", "TEST-POPUP-OPTION-FORM")]
    public async Task InvalidStartShowsSettingsSentenceThenCreates()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        using JsonDocument refused = await sample.PostCommandAsync("settings.set", "{\"scope\":\"application\",\"key\":\"sample.counter.startValue\",\"value\":\"-5\"}");
        string expected = refused.RootElement.GetProperty("error").GetProperty("message").GetString()!;
        _ = await sample.PostCommandAsync("settings.discard", "{\"scope\":\"application\"}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        await Page.Locator("[data-test=open-new-counter]").ClickAsync();
        ILocator form = Page.Locator("[data-popup-type='sample.counter.new']");
        ILocator name = form.Locator("[data-setting='sample.counter.name'] input");
        ILocator start = form.Locator("[data-setting='sample.counter.startValue'] input");
        await name.FillAsync("Gamma");
        await name.PressAsync("Tab");
        await start.FillAsync("-5");
        await start.PressAsync("Tab");
        ILocator problem = form.Locator("[data-setting='sample.counter.startValue'] .ni-problem");
        await Assertions.Expect(problem).ToHaveTextAsync(expected);
        await ShotAsync(Page, "popup-1280-option-form-problem");
        await form.Locator("[data-test=form-ok]").ClickAsync(new() { Force = true });
        bool stillOpen = await form.IsVisibleAsync();
        await start.FillAsync("10");
        await start.PressAsync("Tab");
        await Assertions.Expect(problem).ToHaveCountAsync(0);
        await form.Locator("[data-test=form-ok]").ClickAsync();

        await Assertions.Expect(form).ToHaveCountAsync(0);
        await Assertions.Expect(Page.Locator("[data-test=named-counters] li")).ToHaveTextAsync("Gamma: 10");
        await Assert.That(stillOpen).IsTrue();
    }
}

/// <summary>The file browser: navigate, filter, typed and missing paths, multi-select; an agent's answer outside its
/// folders.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class FileBrowserTests : JourneyTest
{
    [Test, Property("Card", "TEST-POPUP-FILE-BROWSER")]
    public async Task NavigateFilterTypeMultiSelectAndAgentRefused()
    {
        string temp = TestRunTemp.CreateFolder("ni-import-").FullName;
        string outside = TestRunTemp.CreateFolder("ni-outside-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(temp, "a.json"), "{}");
            await File.WriteAllTextAsync(Path.Combine(temp, "b.json"), "{}");
            await File.WriteAllTextAsync(Path.Combine(temp, "c.txt"), "x");
            string sub = Directory.CreateDirectory(Path.Combine(temp, "sub")).FullName;
            await File.WriteAllTextAsync(Path.Combine(sub, "d.json"), "{}");
            await using UiSample sample = await UiSample.StartAsync(
                builder => builder.Services.AddSingleton(new Sample.Application.Popups.SampleImportStart(temp)), "--set", "access.restrictAgentFiles=true",
                "--set", "access.agentReadFolders=" + JsonSerializer.Serialize(new[] { temp }));
            await sample.AcceptLicensesAsync();
            await Page.SetViewportSizeAsync(1280, 900);
            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

            await Page.Locator("[data-test=open-import]").ClickAsync();
            ILocator browser = Page.Locator("[data-test=file-browser]");
            ILocator list = browser.Locator("[data-test=file-list]");
            await Assertions.Expect(list.Locator("[data-file='sub']")).ToBeVisibleAsync();
            bool filtered = await list.Locator("[data-file='c.txt']").CountAsync() == 0;
            await list.Locator("[data-file='sub']").DblClickAsync();
            await Assertions.Expect(list.Locator("[data-file='d.json']")).ToBeVisibleAsync();
            await browser.Locator("[data-test=file-up]").ClickAsync();
            await Assertions.Expect(list.Locator("[data-file='a.json']")).ToBeVisibleAsync();

            ILocator path = browser.Locator("[data-test=file-path]");
            await path.FillAsync(Path.Combine(sub, "d.json"));
            await path.PressAsync("Enter");
            await Assertions.Expect(list.Locator("[data-file='d.json']")).ToHaveAttributeAsync("data-selected", "true");
            await path.FillAsync(Path.Combine(temp, "x.json"));
            await path.PressAsync("Enter");
            await Assertions.Expect(browser.Locator("[data-test=file-problem]")).ToHaveTextAsync(Invariant($"{Path.Combine(temp, "x.json")} does not exist."));
            string? disabled = await browser.Locator("[data-test=file-choose]").GetAttributeAsync("aria-disabled");
            await browser.Locator("[data-test=file-up]").ClickAsync();
            await list.Locator("[data-file='a.json']").ClickAsync(new() { Modifiers = [KeyboardModifier.Control] });
            await list.Locator("[data-file='b.json']").ClickAsync(new() { Modifiers = [KeyboardModifier.Control] });
            await browser.Locator("[data-test=file-choose]").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test=import-result]")).ToHaveTextAsync("2 files imported");

            // The agent answers an open file browser with a folder outside its read folders.
            using JsonDocument opened = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"base.fileBrowser\",\"parameters\":{\"mode\":\"folder\"}}"));
            long id = opened.RootElement.GetProperty("id").GetInt64();
            using JsonDocument refused = await sample.PostCommandAsync("ui.popup.answer",
                JsonSerializer.Serialize(new { id, button = "Choose", values = new { paths = new[] { outside } } }));

            await Assert.That(filtered).IsTrue();
            await Assert.That(disabled).IsEqualTo("true");
            await Assert.That(refused.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("NotAllowed");
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }
}
