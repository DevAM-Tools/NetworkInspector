// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>Base commands refuse bad parameters with the code an agent can act on.</summary>
[Category("Slow")] // Slow by design: composes the whole core.
public sealed class StrictCasesCompositionTests
{
    [Test, Property("Card", "TEST-CMD-STRICT-CASES")]
    public async Task BaseCommandsRefuseBadParameters()
    {
        using TempFolder folder = new();
        TestCommands commands = new();
        SampleUi sample = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            commands.RegisterBase(builder.Commands);
            builder.Popups.TryAdd(SampleUi.Rename, out _);
        });
        await TestComposition.AcceptAndLoadAsync(core);

        (string Name, string Json, string Parameter)[] invalid =
        [
            ("sample.counter.add", "{}", "amount"),
            ("sample.counter.add", "{\"amount\":\"two\"}", "amount"),
            ("profiles.create", "{\"name\":\"  \"}", "name"),
            ("ui.theme.set", "{\"value\":\"blue\"}", "value"),
        ];
        foreach ((string name, string json, string parameter) in invalid)
        {
            CommandError error = Expect.Error(await core.Commands.Run(name, json));
            await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
            await Assert.That(error.Parameter).IsEqualTo(parameter);
        }

        await Assert.That(Expect.Error(await core.Commands.Run("ui.theme.set", "{\"value\":\"blue\"}")).Message).Contains("dark, light");
        JsonCommandAnswer delete = await core.Commands.Run("messages.delete", "{\"id\":999999}", CommandOrigin.Mcp, new CommandCallOptions(
            Confirm: true));
        await Assert.That(Expect.Error(delete).Code).IsEqualTo(CommandErrorCode.NotFound);

        long id = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));
        string answer = Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"B\"}}}}");
        await Assert.That((await core.Commands.Run("ui.popup.answer", answer)).Ok).IsTrue();
        await Assert.That(Expect.Error(await core.Commands.Run("ui.popup.answer", answer)).Code).IsEqualTo(CommandErrorCode.NotFound);
    }
}

/// <summary>Only commands declared reachable run before the licenses are accepted.</summary>
[Category("Slow")] // Slow by design: composes the whole core and runs every base command.
public sealed class GateCatalogTests
{
    [Test, Property("Card", "TEST-LICENSE-GATE-CATALOG")]
    public async Task OnlyDeclaredCommandsRunBeforeAcceptance()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await Assert.That(core.Licenses.IsOpen).IsFalse();
        CommandDescriptor[] commands = [.. core.Parts.Services.Registry.Catalog.All.Where(static command => command
            .Owner == BaseCommandSet.Owner)];
        await Assert.That(commands.Length).IsGreaterThan(30);
        foreach (CommandDescriptor command in commands)
        {
            CommandCallOptions options = new(DryRun: command.Kind == CommandKind.Destructive);
            JsonCommandAnswer answer = await core.Commands.Run(command.Name, "{}", CommandOrigin.Rest, options);
            bool gated = !answer.Ok && answer.Error?.Code == CommandErrorCode.LicenseNotAccepted;

            // A reachable command may refuse its parameters or narrow itself (settings.*), but never by the gate's own
            // check order.
            if (!command.ReachableBeforeAcceptance)
            {
                await Assert.That(gated).IsTrue().Because(command.Name);
            }
            else if (command.Name is not ("settings.read" or "settings.set" or "settings.apply" or "settings.discard" or "ui.navigate"))
            {
                await Assert.That(gated).IsFalse().Because(command.Name);
            }
        }

        await Assert.That(Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"messages\"}", CommandOrigin.Rest)).Code)
            .IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"licenses\"}", CommandOrigin.Rest)).Ok).IsTrue();
    }
}

/// <summary>Plugin contributions that throw or hang are contained; the rest keeps working.</summary>
[Category("Slow")] // Slow by design: waits one plugins.callTimeout for a hung close-impact provider.
[NotInParallel("HangingGate")]
public sealed class PluginContributionContainmentTests
{
    [Test, Property("Card", "TEST-BASE-CALLS-CONTRIBUTIONS")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task ThrowingContributionsAreContainedAndOthersKeepWorking()
    {
        using TempFolder folder = new();
        HangingGate.Reset();
        try
        {
            await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
                static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                    .AddBuiltIn<ThrowingContributionsPlugin>()),
                overrides: [new RunOverride(PluginLimits.CallTimeout.Key, "1 s")]);
            await TestComposition.AcceptAndLoadAsync(core);
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = core.Jobs.TryStart(new JobRequest("Waiting job", "Waits for the test.", "test", "Test Owner"),
                async context => await release.Task.WaitAsync(context.Cancellation), out _, out _);

            // The availability answers in the background: a read starts the bounded call, PagesChanged says the failed
            // answer
            // arrived. A read that shows the page off already needs no wait.
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            core.Pages.PagesChanged += (_, _) => answered.TrySetResult();
            if (PageRegistry.AvailabilityOf(core.Pages.Visible.Single(static page => page.Id == "throwing.page")).Enabled)
            {
                await answered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }

            // The page: listed as not enabled with a reason; navigating to it is refused with that reason.
            PageListResult pages = Expect.NotNull(JsonSerializer.Deserialize<PageListResult>(Expect.NotNull((await core
                .Commands.Run("ui.pages")).ResultJson),
                BaseJson.Options));
            PageItem page = pages.Pages.Single(static item => item.Id == "throwing.page");
            await Assert.That(page.Enabled).IsFalse();
            await Assert.That(page.DisabledReason).IsNotNull();
            await Assert.That(pages.Pages.Where(static item => item.Owner == BaseCommandSet.Owner).All(static item =>
                item.Enabled)).IsTrue();
            CommandError navigate = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"throwing.page\"}"));
            await Assert.That(navigate.Code).IsEqualTo(CommandErrorCode.InvalidState);
            await Assert.That(navigate.Message).StartsWith("Page 'throwing.page' is disabled: ");

            // The popup: a valid answer fails and the popup stays open.
            long id = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"throwing.popup\"}"));
            await Assert.That(Expect.Error(await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\"}}"))).Code)
                .IsEqualTo(CommandErrorCode.Failed);
            await Assert.That(core.Popups.Stack.Value.Stack.Any(popup => popup.Id.Value == id)).IsTrue();

            // The close impact: the running job's line within 3 s, without the hung provider's lines.
            Stopwatch watch = Stopwatch.StartNew();
            IReadOnlyList<CloseImpactLine> lines = await core.CloseImpact.ReadAsync();
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(3));
            await Assert.That(lines.Select(static line => line.Group)).IsEquivalentTo(["Jobs"]);

            // A settings apply returns at once while the plugin's handler throws.
            _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, "light", out _);
            watch.Restart();
            _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromMilliseconds(500));

            // One Error per contributor: availability, answer check, close impact, settings handler (the last one
            // arrives from a
            // pool thread, so the test waits for the hub to change).
            TaskCompletionSource four = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Check(object? sender, EventArgs args)
            {
                if (_Errors(core) >= 4)
                {
                    _ = four.TrySetResult();
                }
            }

            core.Messages.Changed += Check;
            Check(null, EventArgs.Empty);
            await four.Task.WaitAsync(TimeSpan.FromSeconds(30));
            core.Messages.Changed -= Check;
            await Assert.That(_Errors(core)).IsEqualTo(4);
            release.TrySetResult();
        }
        finally
        {
            HangingGate.Release();
        }
    }

    /// <summary>The Errors of the plugin's source.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The count.</returns>
    private static int _Errors(CoreComposition core) =>
        core.Messages.Read().Count(static entry => entry.Type == MessageType.Error && entry.Source == "plugin Throwing Contributions Plugin");
}

/// <summary>The close-impact registry.</summary>
public sealed class CloseImpactRegistryTests
{
    [Test]
    public async Task ThrowingProviderSkippedAndReportedOnce()
    {
        CloseImpactRegistry registry = new();
        MessageHub hub = new(TimeProvider.System, TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(
            BaseAppLimits.MessagesTextSize), null);
        PluginContainment containment = new(TestLimits.Live(PluginLimits.AbandonedCalls), TestLimits.Live(PluginLimits
            .CallTimeout),
            PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint), hub, static name => name);
        registry.Attach(containment, hub);
        CloseImpactLine line = new("Jobs", "1 running job will be stopped.");
        registry.Add(static () => throw new InvalidOperationException("provider boom"), "Sample");
        registry.Add(() => [line], "Base");
        await Assert.That(await registry.ReadAsync()).IsEquivalentTo([line]);
        await Assert.That(await registry.ReadAsync()).IsEquivalentTo([line]);
        await Assert.That(hub.Read().Count(static entry => entry.Type == MessageType.Error)).IsEqualTo(1);
    }

    [Test]
    public async Task DisabledPluginProviderIsNotCalled()
    {
        CloseImpactRegistry registry = new();
        MessageHub hub = new(TimeProvider.System, TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(
            BaseAppLimits.MessagesTextSize), null);
        PluginContainment containment = new(TestLimits.Live(PluginLimits.AbandonedCalls), TestLimits.Live(PluginLimits
            .CallTimeout),
            PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint), hub, static name => name);
        registry.Attach(containment, hub);
        int calls = 0;
        registry.Add(() =>
        {
            calls++;
            return [];
        }, "Plugin", "Test.Plugin");
        containment.MarkDisabled("Test.Plugin", "disabled by the test");
        _ = await registry.ReadAsync();
        await Assert.That(calls).IsEqualTo(0);
    }

    [Test]
    [Category("Slow")] // Slow by design: two hung providers wait one call limit of 1 s together.
    [NotInParallel("HangingGate")]
    public async Task TwoHungProvidersWaitOneLimitInTotal()
    {
        HangingGate.Reset();
        try
        {
            CloseImpactRegistry registry = new();
            MessageHub hub = new(TimeProvider.System, TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(
                BaseAppLimits.MessagesTextSize), null);
            PluginContainment containment = new(TestLimits.Live(PluginLimits.AbandonedCalls), TestLimits.Live(
                PluginLimits.CallTimeout, "1 s"),
                PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint), hub, static name => name);
            registry.Attach(containment, hub);
            registry.Add(static () =>
            {
                _ = HangingGate.Wait();
                return [];
            }, "A", "Test.A");
            registry.Add(static () =>
            {
                _ = HangingGate.Wait();
                return [];
            }, "B", "Test.B");
            Stopwatch watch = Stopwatch.StartNew();
            IReadOnlyList<CloseImpactLine> lines = await registry.ReadAsync();
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(1.9));
            await Assert.That(lines.Count).IsEqualTo(0);
        }
        finally
        {
            HangingGate.Release();
        }
    }
}

/// <summary>The base texts.</summary>
public sealed class BaseTextsTests
{
    [Test]
    public async Task GermanCoversEveryPageTitle()
    {
        CoreBuilder builder = new(new CoreOptions(TestComposition.Identity, StartMode.NoUi, null, null, [], null));
        await Assert.That(builder.Texts.Untranslated("de").Any(static text => text.Set == nameof(BaseTexts))).IsFalse();
        await Assert.That(BasePages.All.Select(page => page.Title.Resolve(builder.Texts, "de")))
            .IsEquivalentTo(["Willkommen", "Meldungen", "Aufträge", "Befehle", "Plugins", "Einstellungen", "Über"], CollectionOrdering.Matching);
    }
}
